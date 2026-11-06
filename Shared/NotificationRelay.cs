using System.Net.Http.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Configuration;
using System.Security.Cryptography;
using System.Text;
namespace Library.Integration
{
 public record NotificationEvent(Guid EventId,Guid ReaderId,string Kind,string Message);
 public class NotificationRelay(IServiceScopeFactory scopes,IHttpClientFactory factory,IConfiguration config,ILogger<NotificationRelay> logger):BackgroundService
 {
 public Func<IServiceProvider,CancellationToken,Task<List<NotificationEvent>>> Read {get;set;} = (_,_)=>Task.FromResult(new List<NotificationEvent>());
 public static Guid EventId(Guid id,string kind)=>new Guid(SHA256.HashData(Encoding.UTF8.GetBytes(id+kind)).AsSpan(0,16));
 protected override async Task ExecuteAsync(CancellationToken ct){
 var sent=new HashSet<Guid>();
 try{while(!ct.IsCancellationRequested){
 try{using var scope=scopes.CreateScope();foreach(var item in await Read(scope.ServiceProvider,ct)){if(sent.Contains(item.EventId))continue;using var client=factory.CreateClient();using var response=await client.PostAsJsonAsync((config["Services:Notifications"]??"https://localhost:7269")+"/internal/notifications/events",item,ct);if(response.IsSuccessStatusCode)sent.Add(item.EventId);}}
 catch(Exception e)when(!ct.IsCancellationRequested){logger.LogWarning("Notification relay: {ErrorType}",e.GetType().Name);}
 await Task.Delay(TimeSpan.FromSeconds(5),ct);
 }}catch(OperationCanceledException)when(ct.IsCancellationRequested){}
 }
 }
}

