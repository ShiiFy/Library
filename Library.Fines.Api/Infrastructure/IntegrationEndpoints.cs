using Library.Fines.Api.Data;using Library.Fines.Api.Models.DbModels;using Library.Fines.Api.Models.Enums;using Microsoft.EntityFrameworkCore;using Npgsql;
namespace Library.Fines.Api.Infrastructure
{
public record LoanCharge(Guid EventId,Guid LoanId,Guid ReaderId,int LateDays,bool Lost);
public class LoanChargeService(FinesDbContext db,IConfiguration config){
public async Task Apply(LoanCharge r,CancellationToken ct){
if(r.EventId==Guid.Empty||r.LoanId==Guid.Empty||r.ReaderId==Guid.Empty||r.LateDays<0||(!r.Lost&&r.LateDays==0))throw new System.ComponentModel.DataAnnotations.ValidationException("Некорректное начисление.");
if(await db.Fines.AnyAsync(x=>x.LoanId==r.LoanId,ct))return;
var amount=Math.Min(1000000m,r.LateDays*config.GetValue("Fines:DailyAmount",5m)+(r.Lost?config.GetValue("Fines:LostAmount",500m):0));
db.Fines.Add(new Fine{LoanId=r.LoanId,ReaderId=r.ReaderId,Amount=amount,Reason=r.Lost?"Утеря книги":"Просрочка возврата",Status=FineStatus.Unpaid});
try{await db.SaveChangesAsync(ct);}catch(DbUpdateException e)when(e.InnerException is PostgresException{SqlState:PostgresErrorCodes.UniqueViolation,ConstraintName:"IX_fines_LoanId"}){db.ChangeTracker.Clear();}
}}
public static class IntegrationEndpoints{public static void MapIntegrationEndpoints(this WebApplication app){
app.MapPost("/internal/fines/loan-charges",async(LoanCharge r,LoanChargeService service,CancellationToken ct)=>{await service.Apply(r,ct);return Results.NoContent();});
}}
}
