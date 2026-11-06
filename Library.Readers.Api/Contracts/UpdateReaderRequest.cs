using System.ComponentModel.DataAnnotations;

namespace Library.Readers.Api.Contracts
{
    public class UpdateReaderRequest
    {
        [Required(ErrorMessage = "Укажите имя читателя.")]
        [StringLength(200, MinimumLength = 2)]
        public string FullName { get; set; } = string.Empty;

        [Required(ErrorMessage = "Укажите электронную почту.")]
        [EmailAddress(ErrorMessage = "Некорректный адрес электронной почты.")]
        [StringLength(254)]
        public string Email { get; set; } = string.Empty;
    }
}
