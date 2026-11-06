using System.ComponentModel.DataAnnotations;
namespace Library.Recommendations.Api.Contracts
{
    public class SetPreferenceRequest
    {
        [StringLength(200)] public string PreferredAuthor { get; set; } = "";
    }
}
