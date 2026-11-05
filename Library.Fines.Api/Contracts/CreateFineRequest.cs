using System.ComponentModel.DataAnnotations;

namespace Library.Fines.Api.Contracts
{
    public class CreateFineRequest
    {
        public Guid ReaderId { get; set; }

        public Guid LoanId { get; set; }

        [Range(
            typeof(decimal),
            "0.01",
            "1000000",
            ParseLimitsInInvariantCulture = true,
            ConvertValueInInvariantCulture = true,
            ErrorMessage = "Сумма штрафа должна быть от 0.01 до 1000000.")]
        public decimal Amount { get; set; }

        [Required]
        [StringLength(500, MinimumLength = 3)]
        public string Reason { get; set; } = string.Empty;
    }
}
