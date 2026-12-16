using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
namespace Khabarwa.Infrastructure.Services;
public sealed record MetaReply(bool Ok,string Value,string ErrorCode);
public sealed class MetaPublishingClient(HttpClient http,IConfiguration configuration)
{
    private string Version=>configuration["Social:GraphVersion"]??"";
    public bool Configured=>Regex.IsMatch(Version,@"^v[0-9]{1,2}\.[0-9]{1,2}$");
    public Task<MetaReply> FacebookAsync(string account,string token,string caption,string url,CancellationToken ct)=>
        SendAsync(HttpMethod.Post,account+"/feed",token,new(){["message"]=caption,["link"]=url},"id",ct);
    public Task<MetaReply> FacebookTextAsync(string account,string token,string caption,CancellationToken ct)=>
        SendAsync(HttpMethod.Post,account+"/feed",token,new(){["message"]=caption},"id",ct);
    public Task<MetaReply> FacebookPhotoAsync(string account,string token,string caption,string imageUrl,CancellationToken ct)=>
        SendAsync(HttpMethod.Post,account+"/photos",token,new(){["url"]=imageUrl,["caption"]=caption},"post_id",ct,fallbackProperty:"id");
    public Task<MetaReply> FacebookCommentAsync(string postId,string token,string message,CancellationToken ct)=>
        SendAsync(HttpMethod.Post,postId+"/comments",token,new(){["message"]=message},"id",ct);
    public Task<MetaReply> ContainerAsync(string account,string token,string caption,string image,CancellationToken ct)=>
        SendAsync(HttpMethod.Post,account+"/media",token,new(){["caption"]=caption,["image_url"]=image},"id",ct);
    public Task<MetaReply> StatusAsync(string container,string token,CancellationToken ct)=>
        SendAsync(HttpMethod.Get,container+"?fields=status_code",token,null,"status_code",ct);
    public Task<MetaReply> InstagramAsync(string account,string token,string container,CancellationToken ct)=>
        SendAsync(HttpMethod.Post,account+"/media_publish",token,new(){["creation_id"]=container},"id",ct);
    private async Task<MetaReply> SendAsync(HttpMethod method,string path,string token,Dictionary<string,string>? fields,string property,CancellationToken ct,string? fallbackProperty=null)
    {
        if(!Configured)throw new InvalidOperationException("Configure Meta Graph version.");
        using var request=new HttpRequestMessage(method,Version+"/"+path);
        request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",token);
        if(fields is not null)request.Content=new FormUrlEncodedContent(fields);
        using var response=await http.SendAsync(request,ct);
        await using var stream=await response.Content.ReadAsStreamAsync(ct);
        using var json=await JsonDocument.ParseAsync(stream,cancellationToken:ct);
        if(response.IsSuccessStatusCode &&
            ((json.RootElement.TryGetProperty(property,out var value) && value.ValueKind==JsonValueKind.String) ||
             (fallbackProperty is not null && json.RootElement.TryGetProperty(fallbackProperty,out value) && value.ValueKind==JsonValueKind.String)))
        {
            var result=value.GetString()??"";
            if(result.Length is >0 and <=128 && Regex.IsMatch(result,@"^[a-zA-Z0-9_]+$"))return new(true,result,"");
        }
        var code="HTTP_"+(int)response.StatusCode;
        if(json.RootElement.TryGetProperty("error",out var error)&&error.ValueKind==JsonValueKind.Object
            && error.TryGetProperty("code",out var number)&&number.TryGetInt32(out var n))code="META_"+n;
        return new(false,"",code);
    }
}
