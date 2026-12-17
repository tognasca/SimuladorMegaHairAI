using System.Net.Http.Json;
using System.Text.Json;

namespace SimuladorMegaHair.Api.Services;

public sealed class PrecoMegaHairPro(IHttpClientFactory clientes,IConfiguration config)
{
    public bool Ativo => config.GetValue<bool>("MegaHairPro:ConsultarPreco");
    private sealed record Cotacao(decimal ValorTotal);
    public async Task<decimal?> Consultar(string metodo,decimal? gramas,string? origem,
        IReadOnlyDictionary<string,int>? extras,CancellationToken ct)
    {
        if(!Ativo || gramas is not (>0 and <=5000) || string.IsNullOrWhiteSpace(origem) ||
            string.IsNullOrWhiteSpace(metodo) || extras?.Values.Any(q=>q!=0)==true ||
            !Uri.TryCreate(config["MegaHairPro:BaseUrl"],UriKind.Absolute,out var url) ||
            url.Scheme!=Uri.UriSchemeHttps || !string.IsNullOrEmpty(url.UserInfo)) return null;
        using var cliente=clientes.CreateClient("MegaHairProPreco");
        for(var i=0;i<2;i++)
        {
            try
            {
                using var resp=await cliente.PostAsJsonAsync(new Uri(url,"/api/simulador-megahair/preco"),
                    new {metodo,quantidadeGramas=gramas,origem},ct);
                if(resp.IsSuccessStatusCode)
                {
                    var dados=await resp.Content.ReadFromJsonAsync<Cotacao>(cancellationToken:ct);
                    return dados?.ValorTotal is >0 and <=99999999 ? dados.ValorTotal : null;
                }
                if((int)resp.StatusCode<500) return null;
            }
            catch(Exception e) when(!ct.IsCancellationRequested && e is HttpRequestException or OperationCanceledException or JsonException) { }
            if(i==0) await Task.Delay(200,ct);
        }
        return null;
    }
}
