using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using SimuladorMegaHair.Api.Controllers;
using SimuladorMegaHair.Api.Seguranca;
using SimuladorMegaHair.Api.Services;
using SimuladorMegaHair.Domain.DTOs;
using SimuladorMegaHair.Infrastructure.Data;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Xunit;

namespace SimuladorMegaHair.Tests;

public class ExperienceTests
{
    [Theory]
    [InlineData("(11) 99999-1212","5511999991212")]
    [InlineData("+55 11 99999-1212","5511999991212")]
    [InlineData("119999",null)]
    [InlineData("11abc999991212",null)]
    public void Telefone(string telefone,string? esperado) =>
        Assert.Equal(esperado,ExperienceService.Telefone(telefone));

    [Fact]
    public void Assinatura()
    {
        var chave=Guid.NewGuid().ToString();
        var mac=HMACSHA256.HashData(Encoding.UTF8.GetBytes(chave),"id:45;request-id:teste;ts:1800000000;"u8);
        var assinatura="ts=1800000000,v1="+Convert.ToHexString(mac);
        Assert.True(NotificacaoPix.Valida(chave,assinatura,"teste","45",1800000000));
        Assert.False(NotificacaoPix.Valida(chave,assinatura,"teste","46",1800000000));
        Assert.False(NotificacaoPix.Valida(chave,assinatura,"teste","45",1800000301));
        Assert.False(NotificacaoPix.Valida(chave,assinatura+",ts=1","teste","45",1800000000));
        Assert.False(NotificacaoPix.Valida("",assinatura,"teste","45",1800000000));
    }

    private class BancoFact : FactAttribute
    {
        public BancoFact()
        {
            if(string.IsNullOrEmpty(Environment.GetEnvironmentVariable("EXPERIENCE_TEST_PG")))
                Skip="Requer PostgreSQL descartável experience_test em localhost.";
        }
    }

    [BancoFact]
    public async Task FluxoPostgres()
    {
        var cs=Environment.GetEnvironmentVariable("EXPERIENCE_TEST_PG")!;
        var destino=new Npgsql.NpgsqlConnectionStringBuilder(cs);
        Assert.Equal("127.0.0.1",destino.Host);
        Assert.Equal("experience_test",destino.Database);
        var op=new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(cs).Options;
        await using var db=new AppDbContext(op);
        await db.Database.MigrateAsync();
        var config=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{
            ["Piloto:OperadorEmail"]="teste@example.invalid",["Creditos:Ativo"]="true",["Creditos:LimiteDiarioGratis"]="0"
        }).Build();
        var servico=new ExperienceService(db,config);
        var painel=new PainelPiloto(db,config);
        var creditos=new CreditosSimulacao(db,config,painel,servico);
        var token=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var hash=CreditosSimulacao.Carteira(token)!;
        var api=new ExperienceController(db,servico,config,new MediaUrlSigner(token,TimeSpan.FromHours(1)),painel);
        api.ControllerContext=new ControllerContext { HttpContext=new DefaultHttpContext() };
        api.Request.Headers["X-Simulador-Carteira"]=token;
        var operador=new ClaimsPrincipal(new ClaimsIdentity(new[]{new Claim(ClaimTypes.Email,"teste@example.invalid")},"test"));
        var cliente=new ClaimsPrincipal();
        var ct=CancellationToken.None;
        Assert.IsType<ForbidResult>(await api.Salvar(new(),ct));
        api.HttpContext.User=operador;
        Assert.IsType<NoContentResult>(await api.Salvar(new(){Promocao=true,EnviarOrcamentoAutomaticamente=false},ct));
        Assert.IsType<NoContentResult>(await api.CriarLink(new("instagram",1,1),ct));
        var links=Assert.IsType<List<Convite>>(Assert.IsType<OkObjectResult>(await api.Links(ct)).Value);
        api.HttpContext.User=cliente;
        var dados=new EntradaExperience("Teste","11999991212",links.First().Token,true);
        Assert.IsType<NoContentResult>(await api.Entrar(dados,ct));
        Assert.Equal(410,Assert.IsType<StatusCodeResult>(await api.Entrar(dados,ct)).StatusCode);
        var pedido=await creditos.PedidoAsync(Guid.NewGuid(),hash,true,ct,2);
        Assert.Equal(14.90m,pedido!.Valor);
        var pagamento=Random.Shared.NextInt64(1,long.MaxValue);
        await creditos.RegistrarPagamentoAsync(pedido.Id,pagamento,ct);
        pedido=await creditos.PorPagamento(pagamento,ct);
        Assert.NotNull(pedido);
        async Task Aprovar()
        {
            await using var outro=new AppDbContext(op);
            var cr=new CreditosSimulacao(outro,config,new(outro,config),new(outro,config));
            await cr.Atualizar(pedido,JsonSerializer.SerializeToElement(new { status="approved" }),ct);
        }
        await Task.WhenAll(Aprovar(),Aprovar(),Aprovar());
        var conta=Assert.IsType<ContaExperience>(Assert.IsType<OkObjectResult>(await api.Conta(ct)).Value);
        Assert.Equal(3,conta.Saldo);
        Assert.Equal(14.90m,conta.Beneficio);
        var reserva=Guid.NewGuid();
        Assert.Equal(CreditosSimulacao.Reserva.Paga,await creditos.ReservarAsync(hash,reserva,ct));
        await creditos.EstornarAsync(reserva);
        await creditos.EstornarAsync(reserva);
        Assert.Equal(3,(await creditos.RecuperarAsync(hash,ct))!.Saldo);
        var sim=new SimulacaoResponse{Id=Guid.NewGuid(),ValorEstimado=1500};
        await servico.Publicar(sim,hash,1500,ct);
        Assert.Equal(0,sim.ValorEstimado);
        Assert.IsType<BadRequestResult>(await api.Pedir(sim.Id,new(false),ct));
        var protocolo=Assert.IsType<Guid>(Assert.IsType<OkObjectResult>(await api.Pedir(sim.Id,new(true),ct)).Value);
        Assert.Equal(protocolo,Assert.IsType<OkObjectResult>(await api.Pedir(sim.Id,new(true),ct)).Value);
        async Task<List<VisualExperience>> Historico() => Assert.IsType<List<VisualExperience>>(Assert.IsType<OkObjectResult>(await api.Historico(ct)).Value);
        Assert.Null((await Historico()).Single().Valor);
        api.Request.Headers["X-Simulador-Carteira"]=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        Assert.Empty(await Historico());
        api.Request.Headers["X-Simulador-Carteira"]=token;
        api.HttpContext.User=operador;
        await api.Salvar(new(){Promocao=true},ct);
        Assert.Null((await Historico()).Single().Valor);
        Assert.IsType<NoContentResult>(await api.Enviar(protocolo,new(1490,false),ct));
        Assert.IsType<ConflictResult>(await api.Enviar(protocolo,new(1490,false),ct));
        Assert.Equal(1490,(await Historico()).Single().Valor);
        Assert.IsType<NoContentResult>(await api.Contratar(protocolo,new(1490,true),ct));
        Assert.IsType<ConflictResult>(await api.Contratar(protocolo,new(1490,true),ct));
        var pedidos=Assert.IsType<List<Atendimento>>(Assert.IsType<OkObjectResult>(await api.Atendimentos(ct)).Value);
        Assert.Equal(14.90m,pedidos.Single(x=>x.Id==protocolo).Desconto);
        api.HttpContext.User=cliente;
        var auto=new SimulacaoResponse{Id=Guid.NewGuid(),ValorEstimado=1200};
        await servico.Publicar(auto,hash,1200,ct);
        await api.Pedir(auto.Id,new(true),ct);
        Assert.Equal(1200,(await Historico()).Single(x=>x.Id==auto.Id).Valor);
        Assert.IsType<NoContentResult>(await api.Agendar(protocolo,ct));
        Assert.IsType<NoContentResult>(await api.Agendar(protocolo,ct));
        db.Simulacoes.Add(new(){Id=auto.Id,FotoOriginalPath="teste",FotoResultadoPath="teste"});
        await db.SaveChangesAsync();
        await api.Excluir(auto.Id,ct);
        Assert.Single(await Historico());
        await ExperienceWorker.Limpar(db,servico.Salao,Path.GetTempPath(),ct);
        var estorno=JsonSerializer.SerializeToElement(new { status="refunded" });
        await creditos.Atualizar(pedido,estorno,ct);
        await creditos.Atualizar(pedido,estorno,ct);
        Assert.Equal(0,(await creditos.RecuperarAsync(hash,ct))!.Saldo);
        var segundo=await creditos.PedidoAsync(Guid.NewGuid(),hash,true,ct,1);
        await creditos.RegistrarPagamentoAsync(segundo!.Id,pagamento-1,ct);
        await creditos.LiberarAsync(segundo.Id,pagamento-1,ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE simulador_creditos_pix SET expira_creditos=now() WHERE id={segundo.Id}");
        await creditos.ReconciliarExpiradasAsync(ct);
        Assert.Equal(0,(await creditos.RecuperarAsync(hash,ct))!.Saldo);
    }
}
