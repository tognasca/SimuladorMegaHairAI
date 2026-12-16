using System.Net.Http.Json;
using SimuladorMegaHair.Domain.DTOs;

namespace SimuladorMegaHair.Web.Services;

public partial class ApiClient
{
    public async Task<T> Experience<T>(string rota, string? carteira=null, object? dados=null, HttpMethod? metodo=null)
    {
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(15));
        using var req=CriarRequisicao(metodo ?? (dados==null ? HttpMethod.Get : HttpMethod.Post),"api/experience/"+rota);
        if(carteira!=null)
        {
            req.Headers.Authorization=null;
            req.Headers.Add("X-Simulador-Carteira",carteira);
        }
        if(dados!=null) req.Content=JsonContent.Create(dados);
        using var resposta=await _http.SendAsync(req,timeout.Token);
        resposta.EnsureSuccessStatusCode();
        if(typeof(T)==typeof(bool)) return (T)(object)true;
        return await resposta.Content.ReadFromJsonAsync<T>(cancellationToken:timeout.Token)
            ?? throw new HttpRequestException("Resposta vazia.");
    }

    public async Task<SimulacaoResponse> Visual(Guid id,string? carteira=null)
    {
        var visual=await Experience<SimulacaoResponse>($"visual/{id}",carteira);
        visual.FotoOriginalUrl=MidiaSimulacao.ParaNavegador(visual.FotoOriginalUrl) ?? "";
        visual.FotoResultadoUrl=MidiaSimulacao.ParaNavegador(visual.FotoResultadoUrl) ?? "";
        return visual;
    }
}
