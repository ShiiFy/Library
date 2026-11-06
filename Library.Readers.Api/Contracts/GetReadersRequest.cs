using System.ComponentModel.DataAnnotations;

namespace Library.Readers.Api.Contracts
{
    public class GetReadersRequest
    {
        [Range(1, 1_000_000)]
        public int Page { get; set; } = 1;

        [Range(1, 100)]
        public int PageSize { get; set; } = 20;

        [StringLength(200)]
        public string? Search { get; set; }

        public bool? IsBlocked { get; set; }
    }
}
