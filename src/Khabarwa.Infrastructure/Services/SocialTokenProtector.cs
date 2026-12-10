using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
namespace Khabarwa.Infrastructure.Services;
public sealed class SocialTokenProtector(IConfiguration configuration)
{
    private byte[] Key()
    {
        var value=Convert.FromBase64String(configuration["Social:EncryptionKey"] ?? "");
        if(value.Length!=32)throw new InvalidOperationException("Social encryption key must contain 32 random bytes.");
        return value;
    }
    public string Protect(Guid account,string token)
    {
        var key=Key();
        try
        {
            var nonce=RandomNumberGenerator.GetBytes(12);
            var clear=Encoding.UTF8.GetBytes(token);
            try
            {
                var encrypted=new byte[clear.Length];var tag=new byte[16];
                using var aes=new AesGcm(key,16);
                aes.Encrypt(nonce,clear,encrypted,tag,account.ToByteArray());
                return Convert.ToBase64String(nonce.Concat(tag).Concat(encrypted).ToArray());
            }
            finally{CryptographicOperations.ZeroMemory(clear);}
        }
        finally{CryptographicOperations.ZeroMemory(key);}
    }
    public string Unprotect(Guid account,string value)
    {
        var key=Key();var bytes=Convert.FromBase64String(value);
        try
        {
            if(bytes.Length<29)throw new CryptographicException("Invalid credential envelope.");
            var clear=new byte[bytes.Length-28];
            try
            {
                using var aes=new AesGcm(key,16);
                aes.Decrypt(bytes.AsSpan(0,12),bytes.AsSpan(28),bytes.AsSpan(12,16),clear,account.ToByteArray());
                return Encoding.UTF8.GetString(clear);
            }
            finally{CryptographicOperations.ZeroMemory(clear);}
        }
        finally{CryptographicOperations.ZeroMemory(key);}
    }
}
