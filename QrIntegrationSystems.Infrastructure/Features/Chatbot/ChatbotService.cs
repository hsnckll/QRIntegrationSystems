using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using QrIntegrationSystems.Application.Features;
using QrIntegrationSystems.Application.Features.Chatbot;
using QrIntegrationSystems.Infrastructure.Configuration;
using QrIntegrationSystems.Infrastructure.Data;

namespace QrIntegrationSystems.Infrastructure.Features.Chatbot
{
    public sealed class ChatbotService : IChatbotService
    {
        private static readonly HttpClient SharedHttpClient = new(new SocketsHttpHandler
        {
            PooledConnectionLifetime = TimeSpan.FromMinutes(10)
        })
        {
            Timeout = TimeSpan.FromSeconds(25)
        };

        private readonly AppDbContext _db;
        private readonly IFeatureGateService _featureGate;
        private readonly PackageConfigProtector _protector;
        private readonly GroqOptions _groq;
        private readonly ILogger<ChatbotService> _logger;

        public ChatbotService(
            AppDbContext db,
            IFeatureGateService featureGate,
            PackageConfigProtector protector,
            IOptions<GroqOptions> groqOptions,
            ILogger<ChatbotService> logger)
        {
            _db = db;
            _featureGate = featureGate;
            _protector = protector;
            _groq = groqOptions.Value;
            _logger = logger;
        }

        public async Task<MenuChatResponseDto?> ChatWithMenuAsync(
            string slug,
            MenuChatRequestDto request,
            CancellationToken ct = default)
        {
            string cleanSlug = slug.Trim().ToLowerInvariant();

            var business = await _db.Businesses
                .AsNoTracking()
                .FirstOrDefaultAsync(b => b.Slug == cleanSlug
                                       && b.IsActive == true
                                       && b.IsDeleted == false, ct);

            if (business == null)
            {
                return null;
            }

            bool hasChatbot = await _featureGate.HasFeatureAsync(business.Id, FeatureCodes.Chatbot, ct);
            if (hasChatbot == false)
            {
                throw new UnauthorizedAccessException("Bu işletme için yapay zeka menü asistanı paketi aktif değil.");
            }

            var activeCategories = await _db.Categories
                .AsNoTracking()
                .Where(c => c.BusinessId == business.Id
                         && c.IsActive == true
                         && c.IsDeleted == false)
                .OrderBy(c => c.SortOrder)
                .Select(c => new { c.Id, c.Name })
                .ToListAsync(ct);

            var activeCategoryIds = activeCategories.Select(c => c.Id).ToList();
            var categoryNameById = activeCategories.ToDictionary(c => c.Id, c => c.Name);

            var rawProducts = activeCategoryIds.Count == 0
                ? new List<(int Id, int CategoryId, string Name, decimal Price, string? Description, string? ImagePath, int SortOrder)>()
                : (await _db.Products
                    .AsNoTracking()
                    .Where(p => p.BusinessId == business.Id
                             && activeCategoryIds.Contains(p.CategoryId)
                             && p.IsActive == true
                             && p.IsDeleted == false)
                    .OrderBy(p => p.SortOrder)
                    .Select(p => new { p.Id, p.CategoryId, p.Name, p.Price, p.Description, p.ImagePath, p.SortOrder })
                    .ToListAsync(ct))
                    .Select(p => (p.Id, p.CategoryId, p.Name, p.Price, p.Description, p.ImagePath, p.SortOrder))
                    .ToList();

            var categories = activeCategories
                .Select(c => new
                {
                    c.Id,
                    c.Name,
                    Products = rawProducts
                        .Where(p => p.CategoryId == c.Id)
                        .Select(p => new MenuChatRecommendationDto
                        {
                            ProductId = p.Id,
                            Name = p.Name,
                            CategoryName = categoryNameById[p.CategoryId],
                            Price = p.Price,
                            Description = p.Description,
                            ImagePath = p.ImagePath
                        })
                        .ToList()
                })
                .ToList();

            var allProducts = categories.SelectMany(c => c.Products).ToList();

            if (allProducts.Count == 0)
            {
                return new MenuChatResponseDto
                {
                    Reply = $"Merhaba! {business.Name} menüsünde şu anda listelenmiş aktif bir ürün bulunmuyor. Ürünler eklendiğinde size damak tadınıza göre önerilerde bulunabilirim.",
                    Recommendations = new List<MenuChatRecommendationDto>()
                };
            }

            // İşletmeye özel Groq API anahtarı ve modeli (yönetim panelinden tanımlanan); yoksa sunucu varsayılanı
            var (resolvedApiKey, resolvedModel) = await ResolveGroqConfigAsync(business.Id, ct);

            if (string.IsNullOrWhiteSpace(resolvedApiKey) == true)
            {
                _logger.LogWarning("İşletme {BusinessId} için Groq API anahtarı tanımlı olmadığından yedek öneri modunda yanıt verildi.", business.Id);
                return BuildFallbackRecommendation(business.Name, request.Message, allProducts);
            }

            var menuBuilder = new StringBuilder();
            foreach (var cat in categories)
            {
                if (cat.Products.Count == 0)
                {
                    continue;
                }

                menuBuilder.AppendLine($"### Kategori: {cat.Name}");
                foreach (var prod in cat.Products)
                {
                    string priceText = prod.Price.ToString("0.##", CultureInfo.InvariantCulture) + " TL";
                    string descText = string.IsNullOrWhiteSpace(prod.Description) == false
                        ? $" — Açıklama: {prod.Description}"
                        : "";
                    menuBuilder.AppendLine($"- [ID:{prod.ProductId}] {prod.Name} ({priceText}){descText}");
                }
            }

            string systemPrompt =
                $"Sen '{business.Name}' işletmesinin sıcakkanlı, bilgili ve kibar dijital menü asistanısın.\n" +
                "Görevin: Müşterinin isteğine, damak tadına veya bütçesine göre SADECE aşağıdaki veritabanı menüsünde yer alan gerçek ürünlerden öneride bulunmaktır.\n" +
                "Kurallar:\n" +
                "1. Kesinlikle menüde olmayan bir ürün veya fiyat uydurma.\n" +
                "2. Yanıtını Türkçe (müşteri başka dilde yazarsa o dilde), samimi, iştah açıcı ve kısa (en fazla 3-4 cümle) tut.\n" +
                "3. Önerdiğin ürünlerin adını ve fiyatını (TL olarak) mesaj içinde doğal şekilde belirt.\n" +
                "4. Yanıtının en son satırına önerdiğin en fazla 3 ürünün ID numarasını şu formatta ekle: [ÜRÜNLER: id1, id2]\n\n" +
                $"=== {business.Name.ToUpperInvariant()} GÜNCEL VERİTABANI MENÜSÜ ===\n" +
                menuBuilder.ToString();

            var messages = new List<object>
            {
                new { role = "system", content = systemPrompt }
            };

            if (request.History != null)
            {
                foreach (var item in request.History.TakeLast(6))
                {
                    if (string.IsNullOrWhiteSpace(item.Content) == true)
                    {
                        continue;
                    }

                    string role = item.Role == "assistant" ? "assistant" : "user";
                    messages.Add(new { role, content = item.Content.Trim() });
                }
            }

            messages.Add(new { role = "user", content = request.Message.Trim() });

            string[] candidateModels = new[]
            {
                string.IsNullOrWhiteSpace(resolvedModel) == false ? resolvedModel.Trim() : "openai/gpt-oss-20b",
                "openai/gpt-oss-20b",
                "openai/gpt-oss-120b",
                "qwen/qwen3.8-27b"
            }.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

            string? rawReply = null;

            foreach (var modelName in candidateModels)
            {
                var payload = new
                {
                    model = modelName,
                    messages,
                    temperature = 0.6,
                    max_tokens = 1024
                };

                using var httpReq = new HttpRequestMessage(HttpMethod.Post, _groq.BaseUrl);
                httpReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", resolvedApiKey.Trim());
                httpReq.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

                try
                {
                    using var httpRes = await SharedHttpClient.SendAsync(httpReq, ct);
                    string body = await httpRes.Content.ReadAsStringAsync(ct);

                    if (httpRes.IsSuccessStatusCode == true)
                    {
                        using var doc = JsonDocument.Parse(body);
                        if (doc.RootElement.TryGetProperty("choices", out var choices) == true && choices.GetArrayLength() > 0)
                        {
                            var first = choices[0];
                            if (first.TryGetProperty("message", out var msg) == true && msg.TryGetProperty("content", out var contentProp) == true)
                            {
                                rawReply = contentProp.GetString();
                                if (string.IsNullOrWhiteSpace(rawReply) == false)
                                {
                                    break;
                                }
                            }
                        }
                    }
                    else
                    {
                        _logger.LogWarning("Groq modeli {Model} başarısız yanıt döndü: {StatusCode}", modelName, (int)httpRes.StatusCode);
                    }
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Groq modeli {Model} çağrılırken hata oluştu.", modelName);
                }
            }

            if (string.IsNullOrWhiteSpace(rawReply) == true)
            {
                return BuildFallbackRecommendation(business.Name, request.Message, allProducts);
            }

            return ParseReplyAndRecommendations(rawReply, allProducts);
        }

        private async Task<(string ApiKey, string Model)> ResolveGroqConfigAsync(int businessId, CancellationToken ct)
        {
            var businessPackages = await _db.BusinessPackages
                .AsNoTracking()
                .Include(bp => bp.Package)
                .Where(bp => bp.BusinessId == businessId && bp.IsActive == true && bp.Package.IsActive == true)
                .OrderBy(bp => bp.PackageId)
                .ToListAsync(ct);

            string apiKey = "";
            string model = "";

            foreach (var bp in businessPackages)
            {
                if (bp.Package.HasFeature(FeatureCodes.Chatbot) == false)
                {
                    continue;
                }

                var raw = PackageConfigProtector.ParseRawConfig(bp.ConfigJson);
                if (string.IsNullOrWhiteSpace(apiKey) == true
                    && raw.TryGetValue("groqApiKey", out string? encryptedKey) == true
                    && string.IsNullOrWhiteSpace(encryptedKey) == false)
                {
                    apiKey = _protector.Unprotect(encryptedKey).Trim();
                }

                if (string.IsNullOrWhiteSpace(model) == true
                    && raw.TryGetValue("groqModel", out string? configuredModel) == true
                    && string.IsNullOrWhiteSpace(configuredModel) == false)
                {
                    model = configuredModel.Trim();
                }
            }

            if (string.IsNullOrWhiteSpace(apiKey) == true && string.IsNullOrWhiteSpace(_groq.ApiKey) == false)
            {
                apiKey = _groq.ApiKey.Trim();
            }

            if (string.IsNullOrWhiteSpace(model) == true)
            {
                model = string.IsNullOrWhiteSpace(_groq.Model) == false ? _groq.Model.Trim() : "openai/gpt-oss-20b";
            }

            return (apiKey, model);
        }

        private static MenuChatResponseDto ParseReplyAndRecommendations(
            string rawReply,
            List<MenuChatRecommendationDto> allProducts)
        {
            string cleaned = Regex.Replace(rawReply, @"<think>[\s\S]*?</think>", "", RegexOptions.IgnoreCase).Trim();
            cleaned = Regex.Replace(cleaned, @"<think>[\s\S]*$", "", RegexOptions.IgnoreCase).Trim();

            var recommendedIds = new List<int>();
            var match = Regex.Match(cleaned, @"\[(?:ÜRÜNLER|URUNLER|PRODUCTS)\s*:\s*([^\]]+)\]", RegexOptions.IgnoreCase);
            if (match.Success == true)
            {
                string idsPart = match.Groups[1].Value;
                foreach (Match numMatch in Regex.Matches(idsPart, @"\d+"))
                {
                    if (int.TryParse(numMatch.Value, out int parsedId) == true && recommendedIds.Contains(parsedId) == false)
                    {
                        recommendedIds.Add(parsedId);
                    }
                }

                cleaned = cleaned.Replace(match.Value, "").Trim();
            }

            var recommendations = new List<MenuChatRecommendationDto>();
            foreach (int id in recommendedIds)
            {
                var found = allProducts.FirstOrDefault(p => p.ProductId == id);
                if (found != null && recommendations.Count < 3)
                {
                    recommendations.Add(found);
                }
            }

            if (recommendations.Count == 0)
            {
                var tr = new CultureInfo("tr-TR");
                string lowerReply = cleaned.ToLower(tr);
                foreach (var prod in allProducts)
                {
                    if (lowerReply.Contains(prod.Name.ToLower(tr)) == true && recommendations.Count < 3)
                    {
                        recommendations.Add(prod);
                    }
                }
            }

            return new MenuChatResponseDto
            {
                Reply = cleaned,
                Recommendations = recommendations
            };
        }

        private static MenuChatResponseDto BuildFallbackRecommendation(
            string businessName,
            string userMessage,
            List<MenuChatRecommendationDto> allProducts)
        {
            var tr = new CultureInfo("tr-TR");
            string q = (userMessage ?? "").ToLower(tr);
            bool prefersAffordable = q.Contains("uygun") == true || q.Contains("ucuz") == true || q.Contains("ekonomik") == true;

            var scored = allProducts
                .Select(p =>
                {
                    string haystack = $"{p.Name} {p.CategoryName} {p.Description}".ToLower(tr);
                    int score = 0;

                    foreach (var rawWord in q.Split(new[] { ' ', ',', '.', '?', '!', ':', ';' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        if (rawWord.Length >= 3 && haystack.Contains(rawWord) == true)
                        {
                            score += 3;
                        }
                    }

                    if (q.Contains("tatlı") == true && ContainsAny(haystack, "tatlı", "cheesecake", "brownie", "tiramisu", "magnolia", "künefe", "baklava", "sütlaç", "waffle", "profiterol", "sufle", "pasta"))
                    {
                        score += 5;
                    }
                    if (ContainsAny(q, "içecek", "kahve", "soğuk", "sıcak", "serin", "ferah") && ContainsAny(haystack, "içecek", "kahve", "latte", "mocha", "americano", "çay", "limonata", "ayran", "frozen", "milkshake", "su", "soda", "meşrubat", "şalgam"))
                    {
                        score += 5;
                    }
                    if (ContainsAny(q, "doyurucu", "yemek", "ana", "et", "tavuk", "balık") && ContainsAny(haystack, "döner", "dürüm", "burger", "pizza", "pide", "kebap", "balık", "levrek", "çupra", "makarna", "sandviç", "tost", "ana yemek"))
                    {
                        score += 4;
                    }
                    if (ContainsAny(q, "hafif", "salata", "fit", "diyet") && ContainsAny(haystack, "salata", "ızgara", "hafif", "şekersiz", "düşük kalori", "çorba", "meze"))
                    {
                        score += 4;
                    }

                    return new { Product = p, Score = score };
                })
                .OrderByDescending(x => x.Score)
                .ThenBy(x => prefersAffordable == true ? x.Product.Price : 0m)
                .ThenBy(x => x.Product.ProductId)
                .Take(3)
                .Select(x => x.Product)
                .ToList();

            string names = string.Join(", ", scored.Select(s => $"{s.Name} ({s.Price:0.##} TL)"));
            string reply = $"{businessName} menümüzden sizin için şu seçenekleri önerebilirim: {names}. Afiyet olsun!";

            return new MenuChatResponseDto
            {
                Reply = reply,
                Recommendations = scored
            };
        }

        private static bool ContainsAny(string text, params string[] keywords)
        {
            foreach (var keyword in keywords)
            {
                if (text.Contains(keyword) == true)
                {
                    return true;
                }
            }
            return false;
        }
    }
}
