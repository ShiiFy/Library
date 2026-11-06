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
namespace Library.Integration
{
 public static class IntegrationExtensions
 {
 public static void AddLibraryIntegration(this WebApplicationBuilder builder)
 {
 var dir=new DirectoryInfo(builder.Environment.ContentRootPath);
 while(dir!=null&&!File.Exists(Path.Combine(dir.FullName,"Directory.Build.props")))dir=dir.Parent;
 if(dir!=null)builder.Configuration.AddJsonFile(Path.Combine(dir.FullName,"integration.settings.json"),true,true).AddEnvironmentVariables();
 builder.Services.AddHttpClient();
 builder.Services.ConfigureAll<HttpClientFactoryOptions>(o=>o.HttpClientActions.Add(c=>{
 var key=builder.Configuration["Auth:InternalKey"];if(!string.IsNullOrEmpty(key))c.DefaultRequestHeaders.TryAddWithoutValidation("X-Library-Key",key);
 }));
 builder.Services.AddCors(o=>o.AddPolicy("frontend",p=>p.WithOrigins(builder.Configuration.GetSection("Frontend:Origins").Get<string[]>()??new[]{"http://localhost:5173","http://localhost:3000"}).AllowAnyHeader().AllowAnyMethod().WithExposedHeaders("X-Request-ID")));
 }
 public static IApplicationBuilder UseLibraryAccess(this IApplicationBuilder app,string service,bool colleague=false)
 {
 app.UseCors("frontend");
 return app.Use(async(context,next)=>{
 var path=context.Request.Path.Value??"";var method=context.Request.Method;var cfg=context.RequestServices.GetRequiredService<IConfiguration>();
 if(path.StartsWith("/health")||path.StartsWith("/ready")||path.StartsWith("/openapi")||service=="Auth"){await next(context);return;}
 var key=cfg["Auth:InternalKey"];var provided=context.Request.Headers["X-Library-Key"].ToString();
 var internalCall=!string.IsNullOrEmpty(key)&&key.Length>=32&&CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(key)),SHA256.HashData(Encoding.UTF8.GetBytes(provided)));
 if(path.StartsWith("/internal/readers/")&&method=="PUT"&&service=="Readers"){await next(context);return;}
 if(internalCall){await next(context);return;}
 if(path.StartsWith("/internal/")){context.Response.StatusCode=401;return;}
 if(!colleague&&method=="GET"&&(service=="Catalog"||service=="Inventory"||service=="Reviews"||path.StartsWith("/api/book-demands"))){await next(context);return;}
 var authorization=context.Request.Headers.Authorization.ToString();
 if(!authorization.StartsWith("Bearer ",StringComparison.OrdinalIgnoreCase)){context.Response.StatusCode=401;return;}
 using var http=new HttpClient{Timeout=TimeSpan.FromSeconds(5)};
 using var authRequest=new HttpRequestMessage(HttpMethod.Get,(cfg["Services:AuthBaseUrl"]??"https://localhost:7266")+"/api/auth/me");
 authRequest.Headers.TryAddWithoutValidation("Authorization",authorization);
 JsonDocument? identity=null;
 try{using var response=await http.SendAsync(authRequest,context.RequestAborted);if(!response.IsSuccessStatusCode){context.Response.StatusCode=response.StatusCode==System.Net.HttpStatusCode.Unauthorized?401:503;return;}identity=JsonDocument.Parse(await response.Content.ReadAsStringAsync(context.RequestAborted));}
 catch(HttpRequestException){context.Response.StatusCode=503;return;}
 catch(OperationCanceledException)when(!context.RequestAborted.IsCancellationRequested){context.Response.StatusCode=503;return;}
 using(identity){
 var uid=identity.RootElement.GetProperty("id").GetGuid();var role=identity.RootElement.GetProperty("role").GetString();
 if(colleague||role is "admin" or "librarian"){await next(context);return;}
 var parts=path.Trim('/').Split('/');var root=parts.Length>1?parts[1]:"";
 var allow=false;
 if(service=="Recommendations")allow=parts.Length>=4&&Guid.TryParse(parts[3],out var target)&&target==uid;
 if(service=="Readers")allow=parts.Length==3&&Guid.TryParse(parts[2],out var target)&&target==uid&&method is "GET" or "PUT";
 if(service=="Fines"&&parts.Length==5&&parts[2]=="readers")allow=Guid.TryParse(parts[3],out var target)&&target==uid&&method=="GET";
 if(service is "Fines" or "Payments" or "Donations" &&parts.Length==2&&root!="book-demands"&&method=="GET"){
 var query=QueryHelpers.ParseQuery(context.Request.QueryString.Value);
 query["readerId"]=uid.ToString();context.Request.QueryString=QueryString.Create(query.SelectMany(x=>x.Value.Select(v=>new KeyValuePair<string,string?>(x.Key,v))));allow=true;
 }
 if(service is "Reviews" or "Donations" &&parts.Length==2&&root!="book-demands"&&method=="POST"){
 context.Request.EnableBuffering();try{using var body=await JsonDocument.ParseAsync(context.Request.Body,cancellationToken:context.RequestAborted);allow=body.RootElement.TryGetProperty("readerId",out var id)&&id.TryGetGuid(out var owner)&&owner==uid;}catch(JsonException){context.Response.StatusCode=400;return;}finally{context.Request.Body.Position=0;}
 }
 async Task<bool> Owns(string url){
 using var req=new HttpRequestMessage(HttpMethod.Get,url);req.Headers.TryAddWithoutValidation("X-Library-Key",key);
 using var res=await http.SendAsync(req,context.RequestAborted);if(!res.IsSuccessStatusCode)return false;
 using var json=JsonDocument.Parse(await res.Content.ReadAsStringAsync(context.RequestAborted));return json.RootElement.TryGetProperty("readerId",out var v)&&v.TryGetGuid(out var owner)&&owner==uid;
 }
 if(service=="Payments"&&parts.Length==2&&method=="POST"){
 context.Request.EnableBuffering();try{using var body=await JsonDocument.ParseAsync(context.Request.Body,cancellationToken:context.RequestAborted);if(body.RootElement.TryGetProperty("fineId",out var f)&&f.TryGetGuid(out var fid))allow=await Owns((cfg["Services:FinesBaseUrl"]??"https://localhost:7258")+"/api/fines/"+fid);}catch(JsonException){context.Response.StatusCode=400;return;}finally{context.Request.Body.Position=0;}
 }
 if(parts.Length==3&&Guid.TryParse(parts[2],out var entityId)&&
 ((service is "Fines" or "Payments" or "Donations")&&method=="GET"||service=="Reviews"&&method is "PUT" or "DELETE")){
 allow=await Owns($"{context.Request.Scheme}://localhost:{context.Connection.LocalPort}/api/{root}/{entityId}");
 }
 if(!allow){context.Response.StatusCode=403;return;}
 await next(context);
 }
 });
 }
 }
}

