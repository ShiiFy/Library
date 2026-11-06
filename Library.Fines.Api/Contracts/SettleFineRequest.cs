using System.ComponentModel.DataAnnotations;

namespace Library.Fines.Api.Contracts
{
    public class SettleFineRequest
    {
        public Guid PaymentId { get; set; }

        [Range(
            typeof(decimal),
            "0.01",
            "1000000",
            ParseLimitsInInvariantCulture = true,
            ConvertValueInInvariantCulture = true)]
        public decimal Amount { get; set; }
    }
}
