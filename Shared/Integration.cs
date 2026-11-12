using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
namespace Library.Integration
{
 public static class IntegrationExtensions
 {
 public static async Task MigrateLibraryDatabaseAsync<TContext>(this WebApplication app)
     where TContext : DbContext
 {
     if (!app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
         return;

     await using var scope = app.Services.CreateAsyncScope();
     await scope.ServiceProvider.GetRequiredService<TContext>().Database.MigrateAsync();
 }

 public static void AddLibraryIntegration(this WebApplicationBuilder builder)
 {
 var dir=new DirectoryInfo(builder.Environment.ContentRootPath);
 while(dir!=null&&!File.Exists(Path.Combine(dir.FullName,"Directory.Build.props")))dir=dir.Parent;
 if(dir!=null)builder.Configuration.AddJsonFile(Path.Combine(dir.FullName,"integration.settings.json"),true,true).AddEnvironmentVariables();
 builder.Services.AddHttpClient();
 builder.Services.AddHttpClient("LibraryAccess", client => client.Timeout = TimeSpan.FromSeconds(5));
 builder.Services.ConfigureAll<HttpClientFactoryOptions>(o=>o.HttpClientActions.Add(c=>{
 var key=builder.Configuration["Auth:InternalKey"];if(!string.IsNullOrEmpty(key))c.DefaultRequestHeaders.TryAddWithoutValidation("X-Library-Key",key);
 }));
 builder.Services.AddCors(o=>o.AddPolicy("frontend",p=>p.WithOrigins(builder.Configuration.GetSection("Frontend:Origins").Get<string[]>()??new[]{"http://localhost:5173","http://localhost:3000"}).AllowAnyHeader().AllowAnyMethod().WithExposedHeaders("X-Request-ID")));
 }
 public static IApplicationBuilder UseLibraryAccess(this IApplicationBuilder app,string service,bool colleague=false)
 {
 app.UseCors("frontend");
 return app.Use(async(context,next)=>{
 var path=context.Request.Path;var method=context.Request.Method;var cfg=context.RequestServices.GetRequiredService<IConfiguration>();
 if(path.StartsWithSegments("/health")||path.StartsWithSegments("/ready")||path.StartsWithSegments("/openapi")||service=="Auth"){await next(context);return;}
 var key=cfg["Auth:InternalKey"];var provided=context.Request.Headers["X-Library-Key"].ToString();
 var internalCall=!string.IsNullOrEmpty(key)&&key.Length>=32&&CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(key)),SHA256.HashData(Encoding.UTF8.GetBytes(provided)));
 // The Auth provisioning endpoint validates its own X-Provisioning-Key.
 if(path.StartsWithSegments("/internal/readers",out var provisionPath)&&Guid.TryParse(provisionPath.Value?.Trim('/'),out _)&&method=="PUT"&&service=="Readers"){await next(context);return;}
 if(internalCall){await next(context);return;}
 if(path.StartsWithSegments("/internal")){context.Response.StatusCode=401;return;}
 if(!colleague&&method=="GET"&&(service=="Catalog"||service=="Inventory"||service=="Reviews"||path.StartsWithSegments("/api/book-demands"))){await next(context);return;}
 var authorization=context.Request.Headers.Authorization.ToString();
 if(!authorization.StartsWith("Bearer ",StringComparison.OrdinalIgnoreCase)){context.Response.StatusCode=401;return;}
 using var http=context.RequestServices.GetRequiredService<IHttpClientFactory>().CreateClient("LibraryAccess");
 using var authRequest=new HttpRequestMessage(HttpMethod.Get,(cfg["Services:AuthBaseUrl"]??"https://localhost:7266").TrimEnd('/')+"/api/auth/me");
 authRequest.Headers.TryAddWithoutValidation("Authorization",authorization);
 JsonDocument? identity=null;
 try{using var response=await http.SendAsync(authRequest,context.RequestAborted);if(!response.IsSuccessStatusCode){context.Response.StatusCode=response.StatusCode==System.Net.HttpStatusCode.Unauthorized?401:503;return;}identity=JsonDocument.Parse(await response.Content.ReadAsStringAsync(context.RequestAborted));}
 catch(HttpRequestException){context.Response.StatusCode=503;return;}
 catch(OperationCanceledException)when(!context.RequestAborted.IsCancellationRequested){context.Response.StatusCode=503;return;}
 using(identity){
 var uid=identity.RootElement.GetProperty("id").GetGuid();var role=identity.RootElement.GetProperty("role").GetString();
 context.Items["LibraryUserId"]=uid;
 if(colleague||role is "admin" or "librarian"){await next(context);return;}
 var parts=(path.Value??"").Trim('/').Split('/');var root=parts.Length>1?parts[1].ToLowerInvariant():"";
 var allow=service=="Donations" && root=="demand-submissions" && parts.Length==2 && method=="POST";
 if(service=="Recommendations")allow=parts.Length>=4&&Guid.TryParse(parts[3],out var target)&&target==uid;
 if(service=="Readers")allow=parts.Length==3&&Guid.TryParse(parts[2],out var target)&&target==uid&&method is "GET" or "PUT";
 if(service=="Fines"&&parts.Length==5&&parts[2].Equals("readers",StringComparison.OrdinalIgnoreCase))allow=Guid.TryParse(parts[3],out var target)&&target==uid&&method=="GET";
 if(service is "Fines" or "Payments" or "Donations" &&parts.Length==2&&root!="book-demands"&&root!="demand-submissions"&&method=="GET"){
 var query=QueryHelpers.ParseQuery(context.Request.QueryString.Value);
 query["readerId"]=uid.ToString();context.Request.QueryString=QueryString.Create(query.SelectMany(x=>x.Value.Select(v=>new KeyValuePair<string,string?>(x.Key,v))));allow=true;
 }
 if(service is "Reviews" or "Donations" &&parts.Length==2&&root!="book-demands"&&root!="demand-submissions"&&method=="POST"){
 context.Request.EnableBuffering();try{using var body=await JsonDocument.ParseAsync(context.Request.Body,cancellationToken:context.RequestAborted);allow=ReadGuid(body.RootElement,"readerId")==uid;}catch(JsonException){context.Response.StatusCode=400;return;}finally{context.Request.Body.Position=0;}
 }
 async Task<bool> Owns(string url){
 using var req=new HttpRequestMessage(HttpMethod.Get,url);
 using var res=await http.SendAsync(req,context.RequestAborted);if(!res.IsSuccessStatusCode)return false;
 using var json=JsonDocument.Parse(await res.Content.ReadAsStringAsync(context.RequestAborted));return json.RootElement.TryGetProperty("readerId",out var v)&&v.TryGetGuid(out var owner)&&owner==uid;
 }
 if(service=="Payments"&&parts.Length==2&&method=="POST"){
 context.Request.EnableBuffering();try{using var body=await JsonDocument.ParseAsync(context.Request.Body,cancellationToken:context.RequestAborted);if(ReadGuid(body.RootElement,"fineId") is Guid fid)allow=await Owns((cfg["Services:FinesBaseUrl"]??"https://localhost:7258").TrimEnd('/')+"/api/fines/"+fid);}catch(JsonException){context.Response.StatusCode=400;return;}catch(HttpRequestException){context.Response.StatusCode=503;return;}catch(OperationCanceledException)when(!context.RequestAborted.IsCancellationRequested){context.Response.StatusCode=503;return;}finally{context.Request.Body.Position=0;}
 }
 if(parts.Length==3&&Guid.TryParse(parts[2],out var entityId)&&
 ((service is "Fines" or "Payments" or "Donations")&&method=="GET"||service=="Reviews"&&method is "PUT" or "DELETE")){
 try{allow=await Owns($"{context.Request.Scheme}://localhost:{context.Connection.LocalPort}/api/{root}/{entityId}");}
 catch(HttpRequestException){context.Response.StatusCode=503;return;}
 catch(OperationCanceledException)when(!context.RequestAborted.IsCancellationRequested){context.Response.StatusCode=503;return;}
 }
 if(!allow){context.Response.StatusCode=403;return;}
 await next(context);
 }
 });
 }

 private static Guid? ReadGuid(JsonElement body, string field)
 {
     if (body.ValueKind != JsonValueKind.Object)
         return null;

     Guid? result = null;
     foreach (var property in body.EnumerateObject())
         if (property.Name.Equals(field, StringComparison.OrdinalIgnoreCase))
             result = property.Value.ValueKind == JsonValueKind.String && property.Value.TryGetGuid(out var id)
                 ? id : null;
     return result;
 }
 }
}

