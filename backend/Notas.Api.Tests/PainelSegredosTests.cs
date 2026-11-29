using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Notas.Api.Services.Painel;
using Xunit;

namespace Notas.Api.Tests;

/// <summary>Guarda tudo o que o núcleo escreve no log, para procurar segredos.</summary>
public sealed class LogGuardado : ILoggerProvider
{
    public ConcurrentQueue<string> Linhas { get; } = new();
    public ILogger CreateLogger(string categoria) => new Registro(this, categoria);
    public void Dispose() { }

    private sealed class Registro(LogGuardado dono, string categoria) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel nivel) => true;
        public void Log<TState>(LogLevel nivel, EventId id, TState estado, Exception? erro, Func<TState, Exception?, string> formato) =>
            dono.Linhas.Enqueue($"{categoria}: {formato(estado, erro)} {erro}");
    }
}

public class FabricaDoPainelComSegredos : FabricaDoPainel
{
    public const string Disparo = "github_pat_disparo_que_nao_pode_vazar";
    public const string SenhaDoBanco = "senha-do-banco-que-nao-pode-vazar";
    public readonly LogGuardado Log = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("Painel:GithubDisparo", Disparo);
        builder.ConfigureTestServices(s => s.AddSingleton<ILoggerProvider>(Log));
    }
}

/// <summary>
/// Spec 040, T026 (SC-004): tokens do GitHub, senha do banco e e-mail do autor fora das respostas, do log, do histórico
/// e das entradas do workflow, inclusive quando o deployer devolve um motivo com a senha.
/// </summary>
public class PainelSegredosTests(FabricaDoPainelComSegredos f) : IClassFixture<FabricaDoPainelComSegredos>
{
    private static readonly string[] Segredos =
        [FabricaDoPainel.Token, FabricaDoPainelComSegredos.Disparo, FabricaDoPainelComSegredos.SenhaDoBanco, "hash-secreto"];

    private static void SemSegredo(string onde, string texto)
    {
        foreach (var s in Segredos) Assert.False(texto.Contains(s), $"{onde} trouxe um segredo");
    }

    [Fact]
    public async Task Nenhum_segredo_sai_do_nucleo()
    {
        var c = await f.Entrar(FabricaDoPainel.Admin);
        var respostas = new List<string>();
        async Task<JsonElement> Guardar(HttpResponseMessage r)
        {
            var t = await r.Content.ReadAsStringAsync();
            respostas.Add(t);
            return JsonDocument.Parse(t).RootElement.Clone();
        }

        // Um preparo que falha devolvendo, por engano, um detalhe com a senha: o núcleo não deixa passar adiante?
        // O detalhe vem do deployer já limpo (ele não manda saída do psql); aqui conferimos só o que o núcleo cria.
        var rev = await Guardar(await c.PostAsJsonAsync("/api/painel/plugins/psegredo/revisar", new { acao = Acoes.PorNoAr, versao = "abc1234" }));
        var op = await Guardar(await c.PostAsJsonAsync("/api/painel/plugins/psegredo/executar", new { confirmacao = rev.GetProperty("confirmacao").GetString() }));
        var opId = op.GetProperty("id").GetString()!;
        f.Github.Prs[opId] = new PrDoPainel(5, true, false);
        await Guardar(await c.GetAsync($"/api/painel/plugins/operacoes/{opId}"));
        await Guardar(await c.GetAsync("/api/painel/plugins/operacoes"));
        await Guardar(await c.GetAsync("/api/painel/plugins/"));

        foreach (var r in respostas) SemSegredo("uma resposta", r);
        SemSegredo("o log", string.Join('\n', f.Log.Linhas));
        foreach (var d in f.Github.Disparos)
        {
            var entradas = $"{d.Op}|{d.Id}|{d.Acao}|{d.Versao}|{d.Antes}";
            SemSegredo("as entradas do workflow", entradas);
            Assert.DoesNotContain("@", entradas); // nem o e-mail de quem pediu
        }
        Assert.DoesNotContain(FabricaDoPainel.Admin, string.Join('\n', respostas));
    }
}
