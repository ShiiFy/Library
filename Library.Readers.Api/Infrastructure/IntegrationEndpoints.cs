using Library.Readers.Api.Services.Interface;
namespace Library.Readers.Api.Infrastructure
{
public static class IntegrationEndpoints {
public static void MapIntegrationEndpoints(this WebApplication app){
app.MapGet("/internal/readers/{id:guid}/eligibility",async(Guid id,IReaderService service,IConfiguration config,CancellationToken ct)=>{
var reader=await service.GetByIdAsync(id,ct);return reader==null?Results.NotFound():Results.Ok(new {Active=!reader.IsBlocked,LoanLimit=config.GetValue("Loans:DefaultLimit",5)});
});
}}
}
