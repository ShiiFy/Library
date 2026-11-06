using System.ComponentModel.DataAnnotations;

namespace Library.Readers.Api.Contracts
{
    public class SetReaderBlockedRequest
    {
        [Required(ErrorMessage = "Укажите состояние блокировки.")]
        public bool? IsBlocked { get; set; }
    }
}
