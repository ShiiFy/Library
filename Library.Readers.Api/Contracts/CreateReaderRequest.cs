using System.ComponentModel.DataAnnotations;

namespace Library.Readers.Api.Contracts
{
    public class CreateReaderRequest
    {
        [Required(ErrorMessage = "Укажите имя читателя.")]
        [StringLength(
        200,
        MinimumLength = 2,
        ErrorMessage = "Имя должно содержать от 2 до 200 символов.")]
        public string FullName { get; set; } = string.Empty;

        [Required(ErrorMessage = "Укажите электронную почту.")]
        [EmailAddress(ErrorMessage = "Некорректный адрес электронной почты.")]
        [StringLength(254)]
        public string Email { get; set; } = string.Empty;
    }
}
