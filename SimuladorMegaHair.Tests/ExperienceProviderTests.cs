using Microsoft.Extensions.Configuration;
using SimuladorMegaHair.Api.Services;
using System.Net;
using System.Net.Http.Json;
using Xunit;

namespace SimuladorMegaHair.Tests;

public class ExperienceProviderTests
{
    public sealed class ClienteTeste(Func<HttpRequestMessage,HttpResponseMessage> resposta)
        : HttpMessageHandler,IHttpClientFactory
    {
        public int Chamadas {get;private set;}
        public HttpClient CreateClient(string name)=>new(this,false){BaseAddress=new Uri("https://teste.invalid/")};
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            Chamadas++;
            return Task.FromResult(resposta(request));
        }
    }

    [Fact]
    public void UploadRemoveMetadadosERejeitaCabecalhoIncompleto()
    {
        using var imagem=new SixLabors.ImageSharp.Image<SixLabors.ImageSharp.PixelFormats.Rgba32>(30,50);
        var perfil=new SixLabors.ImageSharp.Metadata.Profiles.Exif.ExifProfile();
        perfil.SetValue(SixLabors.ImageSharp.Metadata.Profiles.Exif.ExifTag.Artist,"Teste");
        imagem.Metadata.ExifProfile=perfil;
        using var arquivo=new MemoryStream();
        imagem.Save(arquivo,new SixLabors.ImageSharp.Formats.Png.PngEncoder());
        var foto=SimuladorMegaHair.Infrastructure.Services.FotoPrivada.Preparar(arquivo.ToArray());
        Assert.NotNull(foto);
        var info=SixLabors.ImageSharp.Image.Identify(foto);
        Assert.Equal(30,info.Width);
        Assert.Null(info.Metadata.ExifProfile);
        Assert.Null(SimuladorMegaHair.Infrastructure.Services.FotoPrivada.Preparar(new byte[]{255,216,255}));
    }

    [Fact]
    public async Task MegaHairProRespeitaTotalERetentaSemInventarPreco()
    {
        var config=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{
            ["MegaHairPro:ConsultarPreco"]="true",["MegaHairPro:BaseUrl"]="https://teste.invalid/"
        }).Build();
        var falha=true;
        var fake=new ClienteTeste(req=>{
            Assert.Equal("/api/simulador-megahair/preco",req.RequestUri!.AbsolutePath);
            if(falha){falha=false;return new(HttpStatusCode.ServiceUnavailable);}
            return new(HttpStatusCode.OK){Content=JsonContent.Create(new{valorTotal=2456.90m})};
        });
        var api=new PrecoMegaHairPro(fake,config);
        Assert.Equal(2456.90m,await api.Consultar("fita",200,"brasil",null,default));
        Assert.Null(await api.Consultar("fita",null,"brasil",null,default));
        Assert.Null(await api.Consultar("fita",200,"brasil",new Dictionary<string,int>{{"extra",1}},default));
        Assert.Equal(2,fake.Chamadas);
    }
}
