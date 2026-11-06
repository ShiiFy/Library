using Library.Inventory.Api.Data;using Microsoft.EntityFrameworkCore;
namespace Library.Inventory.Api.Infrastructure
{
public static class IntegrationEndpoints{public static void MapIntegrationEndpoints(this WebApplication app){
app.MapGet("/internal/inventory/books/{id:guid}",async(Guid id,IHttpClientFactory factory,CancellationToken ct)=>{
using var response=await factory.CreateClient("Catalog").GetAsync($"api/books/{id}",ct);if(response.StatusCode==System.Net.HttpStatusCode.NotFound)return Results.NotFound();if(!response.IsSuccessStatusCode)return Results.StatusCode(503);return Results.Ok(new{BookId=id});});
app.MapGet("/internal/inventory/copies/{id:guid}",async(Guid id,InventoryDbContext db,CancellationToken ct)=>{
var copy=await db.Items.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==id,ct);return copy==null?Results.NotFound():Results.Ok(new{CopyId=copy.Id,copy.BookId,CanCirculate=copy.Status!="Lost"});});
}}
}
