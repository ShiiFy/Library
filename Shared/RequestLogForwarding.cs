using System.Threading.Channels;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Configuration;
namespace Library.Observability
{
 public record RequestLogEvent(Guid Id,string Service,string Level,string Message,string RequestId);
 public sealed class RequestLogQueue
 {
 private readonly Channel<RequestLogEvent> _channel=Channel.CreateBounded<RequestLogEvent>(new BoundedChannelOptions(1000){FullMode=BoundedChannelFullMode.Wait,SingleReader=true});
 public bool TryWrite(RequestLogEvent item)=>_channel.Writer.TryWrite(item);
 public IAsyncEnumerable<RequestLogEvent> ReadAsync(CancellationToken ct)=>_channel.Reader.ReadAllAsync(ct);
 }
 public sealed class RequestLogWorker(RequestLogQueue queue,IHttpClientFactory factory,IConfiguration configuration,ILogger<RequestLogWorker> logger):BackgroundService
 {
 protected override async Task ExecuteAsync(CancellationToken stoppingToken)
 {
 using var client=factory.CreateClient();
 client.BaseAddress=new Uri((configuration["Services:LoggingBaseUrl"]??"https://localhost:7265").TrimEnd('/')+"/");
 client.Timeout=TimeSpan.FromSeconds(3);
 try {
 await foreach(var item in queue.ReadAsync(stoppingToken)){
 var sent=false;
 for(var attempt=0;attempt<3&&!sent;attempt++){
 try{using var response=await client.PostAsJsonAsync("api/logs",item,stoppingToken);sent=response.IsSuccessStatusCode;if((int)response.StatusCode>=400&&(int)response.StatusCode<500)break;}
 catch(HttpRequestException){}
 catch(OperationCanceledException)when(!stoppingToken.IsCancellationRequested){}
 if(!sent)await Task.Delay(500,stoppingToken);
 }
 if(!sent)logger.LogWarning("Central log delivery failed for event {EventId}",item.Id);
 }
 }catch(OperationCanceledException)when(stoppingToken.IsCancellationRequested){}
 }
 }
 public static class RequestLogExtensions
 {
 public static IServiceCollection AddCentralRequestLogging(this IServiceCollection services)
 {services.AddSingleton<RequestLogQueue>();services.AddHostedService<RequestLogWorker>();return services;}
 public static IApplicationBuilder UseCentralRequestLogging(this IApplicationBuilder app,string service)
 {
 return app.Use(async(context,next)=>{
 var failed=false;
 try{await next(context);}catch{failed=true;throw;}
 finally {
 if(!context.Request.Path.StartsWithSegments("/health")&&!context.Request.Path.StartsWithSegments("/ready")
    && !(context.Request.Path.Equals("/api/auth/me") && context.Request.Headers.ContainsKey("X-Library-Key"))){
 var status=failed?500:context.Response.StatusCode;
 var route=(context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText??"unmatched";
 var item=new RequestLogEvent(Guid.NewGuid(),service,status>=500?"Error":status>=400?"Warning":"Information",$"{context.Request.Method} {route} -> {status}",context.TraceIdentifier);
 if(!context.RequestServices.GetRequiredService<RequestLogQueue>().TryWrite(item))
 context.RequestServices.GetRequiredService<ILogger<RequestLogQueue>>().LogWarning("Central request log queue is full");
 }
 }
 });
 }
 }
}


