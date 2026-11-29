using Notas.Api.Data;
using Notas.Api.Services.Painel;
using Xunit;

namespace Notas.Api.Tests;

/// <summary>Spec 040, T022: as transições da operação (data-model.md), como função pura.</summary>
public class OperacoesDoPainelTests
{
    private static readonly DateTime T0 = new(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);

    private static OperacaoDoPainel Op(string estado, string acao = Acoes.PorNoAr, string? versao = "abc1234", DateTime? atualizada = null) => new()
    {
        Id = "6b1f0c1e-0000-4000-8000-000000000001", PluginId = "novo", Acao = acao, Versao = versao, Estado = estado,
        CriadaEm = T0, AtualizadaEm = atualizada ?? T0,
    };

    private static EstadoDoDeployer NoDeployer(string versao, bool noAr, bool ativo = true, string? falha = null, DateTime? em = null) =>
        new("novo", versao, null, null, noAr, falha, ativo, em);

    private static Avanco Proximo(OperacaoDoPainel op, TimeSpan depois, PrDoPainel? pr = null, EstadoDoDeployer? dep = null) =>
        TransicoesDaOperacao.Proximo(op, T0 + depois, new SituacaoLida(pr, dep));

    [Fact]
    public void Preparando_parado_por_5_minutos_falha_para_poder_repetir()
    {
        Assert.Equal(EstadosDaOperacao.Preparando, Proximo(Op(EstadosDaOperacao.Preparando), TimeSpan.FromMinutes(4)).Estado);
        var a = Proximo(Op(EstadosDaOperacao.Preparando), TimeSpan.FromMinutes(6));
        Assert.Equal(EstadosDaOperacao.Falhou, a.Estado);
        Assert.Contains("reiniciou", a.Motivo);
    }

    [Fact]
    public void Pedindo_pr_vira_pr_aberto_quando_o_pr_aparece_e_falha_sem_ele_em_5_minutos()
    {
        var a = Proximo(Op(EstadosDaOperacao.PedindoPr), TimeSpan.FromMinutes(1), new PrDoPainel(42, true, false));
        Assert.Equal((EstadosDaOperacao.PrAberto, (int?)42), (a.Estado, a.PrNumero));
        Assert.Equal(EstadosDaOperacao.PedindoPr, Proximo(Op(EstadosDaOperacao.PedindoPr), TimeSpan.FromMinutes(4)).Estado);
        Assert.Equal(EstadosDaOperacao.Falhou, Proximo(Op(EstadosDaOperacao.PedindoPr), TimeSpan.FromMinutes(6)).Estado);
    }

    [Fact]
    public void Pr_mesclado_vai_para_o_deploy_e_fechado_sem_merge_cancela()
    {
        Assert.Equal(EstadosDaOperacao.AguardandoDeploy, Proximo(Op(EstadosDaOperacao.PrAberto), TimeSpan.Zero, new PrDoPainel(42, false, true)).Estado);
        var c = Proximo(Op(EstadosDaOperacao.PrAberto), TimeSpan.Zero, new PrDoPainel(42, false, false));
        Assert.Equal(EstadosDaOperacao.Cancelada, c.Estado);
        Assert.Contains("sem merge", c.Motivo);
        // PR aberto não tem prazo: o merge é do dono.
        Assert.Equal(EstadosDaOperacao.PrAberto, Proximo(Op(EstadosDaOperacao.PrAberto), TimeSpan.FromDays(3), new PrDoPainel(42, true, false)).Estado);
        // Um PR que já foi mesclado enquanto a operação pedia o PR pula direto para o deploy.
        Assert.Equal(EstadosDaOperacao.AguardandoDeploy, Proximo(Op(EstadosDaOperacao.PedindoPr), TimeSpan.Zero, new PrDoPainel(42, false, true)).Estado);
    }

    [Fact]
    public void Deploy_conclui_com_a_versao_no_ar_e_falha_com_a_recusa_do_deployer()
    {
        var op = Op(EstadosDaOperacao.AguardandoDeploy);
        Assert.Equal(EstadosDaOperacao.Concluida, Proximo(op, TimeSpan.FromMinutes(2), dep: NoDeployer("abc1234", true)).Estado);
        Assert.Equal(EstadosDaOperacao.AguardandoDeploy, Proximo(op, TimeSpan.FromMinutes(2), dep: NoDeployer("1111111", true)).Estado);
        var f = Proximo(op, TimeSpan.FromMinutes(2), dep: NoDeployer("1111111", true, falha: "abc1234: health sem 200 em 60 s", em: T0.AddMinutes(1)));
        Assert.Equal(EstadosDaOperacao.Falhou, f.Estado);
        Assert.Contains("health sem 200", f.Motivo);
        Assert.Equal(EstadosDaOperacao.Falhou, Proximo(op, TimeSpan.FromMinutes(31)).Estado);
    }

    [Fact]
    public void Falha_antiga_da_mesma_versao_nao_derruba_a_operacao_nova()
    {
        var op = Op(EstadosDaOperacao.AguardandoDeploy, atualizada: T0);
        var velha = NoDeployer("1111111", true, falha: "abc1234: não baixou a imagem", em: T0.AddHours(-2));
        Assert.Equal(EstadosDaOperacao.AguardandoDeploy, Proximo(op, TimeSpan.FromMinutes(1), dep: velha).Estado);
    }

    [Fact]
    public void Desligar_conclui_quando_o_deployer_desliga()
    {
        var op = Op(EstadosDaOperacao.AguardandoDeploy, Acoes.Desligar, versao: null);
        Assert.Equal(EstadosDaOperacao.AguardandoDeploy, Proximo(op, TimeSpan.FromMinutes(1), dep: NoDeployer("abc1234", true)).Estado);
        Assert.Equal(EstadosDaOperacao.Concluida, Proximo(op, TimeSpan.FromMinutes(1), dep: NoDeployer("abc1234", false, ativo: false)).Estado);
    }

    [Theory]
    [InlineData(EstadosDaOperacao.Concluida)]
    [InlineData(EstadosDaOperacao.Falhou)]
    [InlineData(EstadosDaOperacao.Cancelada)]
    public void Estado_final_nao_muda(string estado) =>
        Assert.Equal(estado, Proximo(Op(estado), TimeSpan.FromDays(1), new PrDoPainel(1, false, true), NoDeployer("abc1234", true)).Estado);

    [Fact]
    public void Confirmacao_e_de_uso_unico_do_autor_e_vence_em_5_minutos()
    {
        var relogio = new RelogioFalso(T0);
        var c = new Confirmacoes(relogio);
        var a = c.Criar("u1", "novo", Acoes.PorNoAr, "abc1234", null, false, false);
        Assert.Null(c.Usar(a.Codigo, "u2"));            // outro autor gasta e não leva
        Assert.Null(c.Usar(a.Codigo, "u1"));            // já gasto
        var b = c.Criar("u1", "novo", Acoes.PorNoAr, "abc1234", null, false, false);
        relogio.Agora = T0.AddMinutes(6);
        Assert.Null(c.Usar(b.Codigo, "u1"));            // vencido
        var d = c.Criar("u1", "novo", Acoes.PorNoAr, "abc1234", null, false, false);
        Assert.Equal("novo", c.Usar(d.Codigo, "u1")?.PluginId);
        Assert.Null(c.Usar("qualquer", "u1"));
    }

    private sealed class RelogioFalso(DateTime agora) : TimeProvider
    {
        public DateTime Agora { get; set; } = agora;
        public override DateTimeOffset GetUtcNow() => new(Agora);
    }
}
