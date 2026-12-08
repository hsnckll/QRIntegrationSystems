namespace QrIntegrationSystems.Application.Features.Chatbot
{
    public interface IChatbotService
    {
        Task<MenuChatResponseDto?> ChatWithMenuAsync(string slug, MenuChatRequestDto request, CancellationToken ct = default);
    }
}
