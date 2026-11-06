using System.Security.Cryptography;
using System.Text;
using Library.Readers.Api.Data;
using Library.Readers.Api.Models.DbModels;
using Library.Readers.Api.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc;
namespace Library.Readers.Api.Services
{
 public class ReaderProvisioningService(ReadersDbContext db)
 {
 public async Task EnsureAsync(Guid id,CreateReaderRequest r,CancellationToken ct)
 {
 var existing=await db.Readers.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==id,ct);
 if(existing!=null)return;
 var item=new Reader{Id=id,FullName=r.FullName.Trim(),Email=r.Email.Trim(),LibraryCardNumber=$"LIB-{id:N}"};
 db.Readers.Add(item);
 try{await db.SaveChangesAsync(ct);}
 catch(DbUpdateException e)when(e.InnerException is Npgsql.PostgresException{SqlState:Npgsql.PostgresErrorCodes.UniqueViolation})
 {db.Entry(item).State=EntityState.Detached;if(!await db.Readers.AnyAsync(x=>x.Id==id,ct))throw;}
 }
 }
}
namespace Library.Readers.Api.Controllers
{
 [ApiController,Route("internal/readers")]
 public class ReaderProvisioningController(Library.Readers.Api.Services.ReaderProvisioningService service,IConfiguration config):ControllerBase
 {
 [HttpPut("{id:guid}")]
 public async Task<IActionResult> Ensure(Guid id,CreateReaderRequest r,CancellationToken ct)
 {
 var expected=config["Internal:ProvisioningKey"];var supplied=Request.Headers["X-Provisioning-Key"].ToString();
 if(string.IsNullOrEmpty(expected)||expected.Length<32||!CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(expected)),SHA256.HashData(Encoding.UTF8.GetBytes(supplied))))return Unauthorized();
 if(id==Guid.Empty||r.FullName.Trim().Length<2)return BadRequest();
 await service.EnsureAsync(id,r,ct);return NoContent();
 }
 }
}
