using System.ComponentModel.DataAnnotations;

namespace QrIntegrationSystems.Application.Features.Chatbot
{
    public class MenuChatHistoryItemDto
    {
        [Required, StringLength(20)]
        public string Role { get; set; } = "user";

        [Required, StringLength(1000)]
        public string Content { get; set; } = "";
    }

    public class MenuChatRequestDto
    {
        [Required(ErrorMessage = "Lütfen bir mesaj yazın.")]
        [StringLength(400, MinimumLength = 1, ErrorMessage = "Mesaj en fazla 400 karakter olabilir.")]
        public string Message { get; set; } = "";

        public List<MenuChatHistoryItemDto>? History { get; set; }
    }

    public class MenuChatRecommendationDto
    {
        public int ProductId { get; set; }
        public string Name { get; set; } = null!;
        public string CategoryName { get; set; } = null!;
        public decimal Price { get; set; }
        public string? Description { get; set; }
        public string? ImagePath { get; set; }
    }

    public class MenuChatResponseDto
    {
        public string Reply { get; set; } = "";
        public List<MenuChatRecommendationDto> Recommendations { get; set; } = new();
    }
}
