using System.Security.Cryptography;
using System.Text;

namespace SimuladorMegaHair.Api.Services;

public static class NotificacaoPix
{
    public static bool Valida(string? segredo, string assinatura, string requisicao, string id, long agora)
    {
        if (string.IsNullOrWhiteSpace(segredo) || string.IsNullOrWhiteSpace(requisicao) || requisicao.Length>128 ||
            requisicao.Any(c=>!char.IsAsciiLetterOrDigit(c) && c!='-') || !long.TryParse(id,out var numero)
            || numero<=0 || numero.ToString()!=id) return false;
        string? ts=null, hash=null;
        foreach(var campo in assinatura.Split(',',StringSplitOptions.TrimEntries))
        {
            if(campo.StartsWith("ts=")) { if(ts!=null) return false; ts=campo[3..]; }
            if(campo.StartsWith("v1=")) { if(hash!=null) return false; hash=campo[3..]; }
        }
        if(hash?.Length!=64 || !hash.All(char.IsAsciiHexDigit) || !long.TryParse(ts,out var t)) return false;
        if(ts!.Length==13) t/=1000;
        if(t<agora-300 || t>agora+300) return false;
        var manifesto=$"id:{id};request-id:{requisicao};ts:{ts};";
        var mac=HMACSHA256.HashData(Encoding.UTF8.GetBytes(segredo),Encoding.UTF8.GetBytes(manifesto));
        return CryptographicOperations.FixedTimeEquals(mac,Convert.FromHexString(hash));
    }
}
