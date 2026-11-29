using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using Hub.Plugin;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Notas.Api.Data;
using Notas.Api.Endpoints;
using Notas.Api.Services.Plugins;
using Notas.Api.Services.Sites;

namespace Notas.Api.Services.Painel;

public static class Acoes
{
    public const string PorNoAr = "por-no-ar", Atualizar = "atualizar", Voltar = "voltar", Desligar = "desligar", Religar = "religar";
    public static readonly string[] Todas = [PorNoAr, Atualizar, Voltar, Desligar, Religar];

    /// <summary>A ação do <c>plugins-lock.yml</c> (contracts/workflow.md).</summary>
    public static string DoWorkflow(string acao) => acao switch
    {
        PorNoAr or Religar => "ligar",
        Atualizar or Voltar => "versao",
        _ => "desligar",
    };

    /// <summary>Só pôr no ar e religar preparam o banco: as outras não mexem em papel nem schema.</summary>
    public static bool Prepara(string acao) => acao is PorNoAr or Religar;
}

public static class EstadosDaOperacao
{
    public const string Preparando = "preparando", PedindoPr = "pedindo-pr", PrAberto = "pr-aberto",
        AguardandoDeploy = "aguardando-deploy", Concluida = "concluida", Falhou = "falhou", Cancelada = "cancelada";

    public static bool Final(string estado) => estado is Concluida or Falhou or Cancelada;
}

/// <summary>Uma etapa do histórico da operação. O motivo já vem limpo (sem senha, conexão nem token).</summary>
public record EtapaDaOperacao(string Nome, string Estado, DateTime Em, string? Motivo = null);

/// <summary>O que a leitura encontrou lá fora: o PR da branch e o estado do plug-in no deployer.</summary>
public record SituacaoLida(PrDoPainel? Pr, EstadoDoDeployer? NoDeployer);

/// <param name="Estado">O estado novo (o mesmo quando nada muda).</param>
public record Avanco(string Estado, string? Motivo = null, int? PrNumero = null);

/// <summary>Transições da operação (data-model.md), sem efeito colateral: o serviço só aplica o resultado.</summary>
public static class TransicoesDaOperacao
{
    public static readonly TimeSpan PrazoDoPreparo = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan PrazoDoPr = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan PrazoDoDeploy = TimeSpan.FromMinutes(30);

    public static Avanco Proximo(OperacaoDoPainel op, DateTime agora, SituacaoLida lido)
    {
        var parada = agora - op.AtualizadaEm;
        switch (op.Estado)
        {
            case EstadosDaOperacao.Preparando:
                // O preparo roda dentro do pedido; parado aqui é o núcleo que reiniciou no meio.
                return parada > PrazoDoPreparo
                    ? new(EstadosDaOperacao.Falhou, "o preparo parou no meio (o hub reiniciou?): peça de novo")
                    : new(op.Estado);
            case EstadosDaOperacao.PedindoPr:
                if (lido.Pr is { } novo) return DoPr(novo) ?? new(EstadosDaOperacao.PrAberto, PrNumero: novo.Numero);
                return parada > PrazoDoPr ? new(EstadosDaOperacao.Falhou, "o PR não apareceu em 5 minutos") : new(op.Estado);
            case EstadosDaOperacao.PrAberto:
                return lido.Pr is { } pr ? DoPr(pr) ?? new(op.Estado, PrNumero: pr.Numero) : new(op.Estado);
            case EstadosDaOperacao.AguardandoDeploy:
                return DoDeploy(op, lido.NoDeployer)
                       ?? (parada > PrazoDoDeploy ? new(EstadosDaOperacao.Falhou, "o deploy não chegou ao deployer") : new(op.Estado));
            default:
                return new(op.Estado);
        }
    }

    private static Avanco? DoPr(PrDoPainel pr) =>
        pr.Mesclado ? new(EstadosDaOperacao.AguardandoDeploy, PrNumero: pr.Numero)
        : !pr.Aberto ? new(EstadosDaOperacao.Cancelada, "o PR foi fechado sem merge", pr.Numero)
        : null;

    private static Avanco? DoDeploy(OperacaoDoPainel op, EstadoDoDeployer? e)
    {
        if (op.Acao == Acoes.Desligar)
            return e is null or { Ativo: false } ? new(EstadosDaOperacao.Concluida) : null;
        if (e is { Ativo: true, NoAr: true } && e.Versao == op.Versao) return new(EstadosDaOperacao.Concluida);
        // Só vale uma falha registrada depois que o PR entrou: a de uma tentativa antiga da mesma versão não conta.
        if (e?.UltimaFalha is { } falha && falha.StartsWith(op.Versao + ":", StringComparison.Ordinal)
            && (e.AtualizadoEm is null || e.AtualizadoEm >= op.AtualizadaEm))
            return new(EstadosDaOperacao.Falhou, "o deployer recusou: " + Curto(falha[(op.Versao!.Length + 1)..].Trim()));
        return null;
    }

    public static string Curto(string s) => s.Length > 200 ? s[..200] + "…" : s;
}

/// <summary>Código de uso único da revisão (data-model.md, ConfirmacaoDoPainel): vale 5 minutos, para um autor.</summary>
public record ConfirmacaoDoPainel(string Codigo, string AutorId, string PluginId, string Acao, string? Versao, string? VersaoAntes,
    bool AntesAtivo, bool Congelado, DateTime VenceEm);

/// <summary>As confirmações em memória: o núcleo reiniciado só pede outra revisão.</summary>
public class Confirmacoes(TimeProvider? relogio = null)
{
    public static readonly TimeSpan Validade = TimeSpan.FromMinutes(5);
    private readonly TimeProvider _relogio = relogio ?? TimeProvider.System;
    private readonly ConcurrentDictionary<string, ConfirmacaoDoPainel> _vivas = new();

    public ConfirmacaoDoPainel Criar(string autor, string id, string acao, string? versao, string? antes, bool antesAtivo, bool congelado)
    {
        var agora = _relogio.GetUtcNow().UtcDateTime;
        foreach (var velha in _vivas.Values.Where(c => c.VenceEm <= agora)) _vivas.TryRemove(velha.Codigo, out _);
        var c = new ConfirmacaoDoPainel(Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant(), autor, id, acao,
            versao, antes, antesAtivo, congelado, agora + Validade);
        _vivas[c.Codigo] = c;
        return c;
    }

    /// <summary>Gasta o código. Nulo = vencido, já usado ou de outro autor (410).</summary>
    public ConfirmacaoDoPainel? Usar(string? codigo, string autor)
    {
        if (string.IsNullOrEmpty(codigo) || !_vivas.TryRemove(codigo, out var c)) return null;
        return c.AutorId == autor && c.VenceEm > _relogio.GetUtcNow().UtcDateTime ? c : null;
    }

    /// <summary>Só olha, sem gastar: para pedir a segunda confirmação do congelado sem perder o código.</summary>
    public ConfirmacaoDoPainel? Ver(string? codigo) => codigo is null ? null : _vivas.GetValueOrDefault(codigo);
}

/// <summary>Recusa da revisão ou da execução, com o código HTTP do contrato (contracts/painel-api.md).</summary>
public class RecusaDoPainel(int status, object corpo) : Exception("recusa do painel")
{
    public int Status { get; } = status;
    public object Corpo { get; } = corpo;
}

public record RecursosDaRevisao(int? MemoriaLivreMb, int LimiteDoPluginMb, int? ConexoesLivres, int PoolsSomados);

public record RevisaoDoPainel(string Confirmacao, List<string> Passos, string? LinhaAntes, string? LinhaDepois,
    RecursosDaRevisao? Recursos, List<string> Avisos, bool ExigeSegundaConfirmacao);

public record OperacaoNaTela(string Id, string PluginId, string Acao, string? Versao, string? VersaoAntes, string Estado,
    List<EtapaDaOperacao> Etapas, int? PrNumero, string? PrUrl, DateTime CriadaEm, DateTime AtualizadaEm, DateTime? ConcluidaEm);

/// <summary>
/// Revisar, executar e acompanhar as operações do painel (spec 040, US2 e US3). A situação é calculada na leitura (R9):
/// sem webhook nem tarefa de fundo.
/// </summary>
public class OperacoesDoPainel(AppDbContext db, IOptions<PluginsOptions> plugins, IOptions<PainelOptions> painel,
    IGithubDoPainel github, IDeployerDoPainel deployer, Confirmacoes confirmacoes, ILogger<OperacoesDoPainel> log,
    TimeProvider? relogio = null)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly TimeProvider _relogio = relogio ?? TimeProvider.System;
    private readonly PainelOptions _o = painel.Value;
    private DateTime Agora => _relogio.GetUtcNow().UtcDateTime;

    private string Imagem(string id) => $"ghcr.io/{_o.Dono}/hub-{id}";
    private string Linha(string id, string versao) => $"{id}: {Imagem(id)}@{versao}";

    public async Task<RevisaoDoPainel> Revisar(string autor, string id, string? acao, string? versao, CancellationToken ct)
    {
        var regras = new List<string>();
        if (!RegrasDoManifesto.IdPermitido(id)) regras.Add("id fora das regras do manifesto ou reservado");
        if (acao is null || !Acoes.Todas.Contains(acao)) regras.Add("ação desconhecida");
        else if (acao == Acoes.Desligar && !string.IsNullOrEmpty(versao)) regras.Add("desligar não leva versão");
        else if (acao != Acoes.Desligar && (versao is null || !System.Text.RegularExpressions.Regex.IsMatch(versao, @"\A[0-9a-f]{7}\z")))
            regras.Add("a versão é o commit curto (7 hexadecimais)");
        if (regras.Count > 0) throw new RecusaDoPainel(422, new { regras });
        if (acao == Acoes.Desligar) versao = null;

        var (texto, linhas) = await Registro(ct);
        var atual = linhas.FirstOrDefault(l => l.Id == id);
        switch (acao)
        {
            case Acoes.PorNoAr when atual is not null:
                regras.Add(atual.Ativo ? "o plug-in já está no registro: use atualizar" : "o plug-in está desligado: use religar"); break;
            case Acoes.Religar when atual is not { Ativo: false }:
                regras.Add("religar é para plug-in desligado no registro"); break;
            case Acoes.Atualizar or Acoes.Voltar or Acoes.Desligar when atual is not { Ativo: true }:
                regras.Add("o plug-in não está ligado no registro"); break;
        }
        if (acao is Acoes.Atualizar or Acoes.Voltar && atual?.Versao == versao) regras.Add("essa já é a versão no registro");
        if (regras.Count > 0) throw new RecusaDoPainel(422, new { regras });

        if (await Aberta(id, ct) is { } aberta) throw new RecusaDoPainel(409, new { operacao = Tela(aberta) });
        if (!github.Ligado) throw new RecusaDoPainel(503, new { falta = "o token de leitura do GitHub (PAINEL_GITHUB_LEITURA)" });
        if (!github.PodeDisparar) throw new RecusaDoPainel(503, new { falta = "o token de disparo do GitHub (PAINEL_GITHUB_DISPARO)" });
        if (_o.Avisos(DateOnly.FromDateTime(Agora)).FirstOrDefault(a => a.Contains("venceu")) is { } vencido)
            throw new RecusaDoPainel(503, new { falta = vencido });

        var estados = await Estados(ct);
        var ativos = estados.Values.Where(e => e is { Ativo: true, Manifesto: not null } && e.Id != id).Select(e => e.Manifesto!).ToList();
        var congelado = estados.GetValueOrDefault(id)?.Manifesto?.Congelado ?? false;
        try
        {
            if (await github.PrAbertoDoPluginAsync(id, ct) is { } pr) throw new RecusaDoPainel(409, new { pr });
            if (versao is not null)
            {
                var m = await github.ManifestoAsync(id, versao, ct) is { } j ? RegrasDoManifesto.LerJson(j) : null;
                if (RegrasDoManifesto.Validar(m, id, ativos) is { Count: > 0 } problemas) throw new RecusaDoPainel(422, new { regras = problemas });
                congelado |= m!.Congelado;
                if (!await deployer.ImagemAsync(id, versao, ct))
                    throw new RecusaDoPainel(422, new { regras = new[] { $"a imagem {Imagem(id)}:{versao} ainda não foi publicada" } });
            }
        }
        catch (GithubException e) { throw new RecusaDoPainel(503, new { falta = "o GitHub: " + e.Message }); }
        catch (DeployerException e) { throw new RecusaDoPainel(503, new { falta = "o deployer: " + e.Message }); }

        RecursosDoPainel? recursos = null;
        try { recursos = RecursosLivres.Calcular(await deployer.RecursosAsync(ct), linhas.Count(l => l.Ativo) + (Acoes.Prepara(acao!) ? 1 : 0)); }
        catch (DeployerException e) { log.LogWarning("Painel: recursos na revisão: {Motivo}", e.Message); }

        var avisos = new List<string>(recursos?.Avisos ?? ["O deployer não respondeu: memória e conexões não foram conferidas."]);
        if (acao == Acoes.PorNoAr)
            avisos.Add($"Se a ferramenta precisa de configuração própria (tokens, listas de usuários), ela vai em data/plugins/env/{id}.env na VPS, e isso fica com você.");
        if (congelado) avisos.Add("O plug-in é congelado (spec 034): confirme de novo para mexer nele.");

        var antes = LinhaCrua(texto, id);
        var depois = acao == Acoes.Desligar ? "# " + antes : Linha(id, versao!);
        var c = confirmacoes.Criar(autor, id, acao!, versao, atual?.Versao, atual?.Ativo ?? false, congelado);
        return new RevisaoDoPainel(c.Codigo, Passos(acao!, id), antes, depois,
            recursos is null ? null : new(recursos.MemoriaLivreMb, recursos.LimiteDoPluginMb, recursos.ConexoesLivres, recursos.PoolsSomados),
            avisos, congelado);
    }

    private static List<string> Passos(string acao, string id)
    {
        var l = new List<string>();
        if (Acoes.Prepara(acao)) l.Add($"Preparar o banco de {id}: arquivo de conexão, papel, schema e permissões (nada muda se já existe).");
        l.Add("Abrir um PR no núcleo que muda só a linha do plugins.lock.");
        l.Add("Você confere e faz o merge no GitHub: o painel não faz merge.");
        l.Add(acao == Acoes.Desligar
            ? "O deploy leva a linha; o deployer para o container e mantém tabelas, arquivos e conexão."
            : "O deploy leva a linha; o deployer baixa a imagem, confere o manifesto e só troca se o health responder.");
        return l;
    }

    public async Task<OperacaoNaTela> Executar(string autor, string id, string? codigo, bool confirmaCongelado, CancellationToken ct)
    {
        if (confirmacoes.Ver(codigo) is { } vista && vista.PluginId != id)
            throw new RecusaDoPainel(410, new { motivo = "a confirmação é de outro plug-in: revise de novo" });
        if (confirmacoes.Ver(codigo) is { Congelado: true } && !confirmaCongelado)
            throw new RecusaDoPainel(422, new { regras = new[] { "o plug-in é congelado: confirme de novo" } });
        var c = confirmacoes.Usar(codigo, autor) is { } usada && usada.PluginId == id
            ? usada
            : throw new RecusaDoPainel(410, new { motivo = "a confirmação venceu ou já foi usada: revise de novo" });

        var (_, linhas) = await Registro(ct);
        var atual = linhas.FirstOrDefault(l => l.Id == c.PluginId);
        if (atual?.Versao != c.VersaoAntes || (atual?.Ativo ?? false) != c.AntesAtivo)
            throw new RecusaDoPainel(409, new { motivo = "o registro mudou desde a revisão" });
        if (!github.PodeDisparar) throw new RecusaDoPainel(503, new { falta = "o token de disparo do GitHub (PAINEL_GITHUB_DISPARO)" });

        var agora = Agora;
        var op = new OperacaoDoPainel
        {
            PluginId = c.PluginId, Acao = c.Acao, Imagem = Imagem(c.PluginId), Versao = c.Versao, VersaoAntes = c.VersaoAntes, AutorId = autor,
            Estado = Acoes.Prepara(c.Acao) ? EstadosDaOperacao.Preparando : EstadosDaOperacao.PedindoPr, CriadaEm = agora, AtualizadaEm = agora,
        };
        var etapas = new List<EtapaDaOperacao> { new("pedido", Etapas.Feita, agora) };
        op.Etapas = JsonSerializer.Serialize(etapas, Json);
        db.OperacoesDoPainel.Add(op);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException)
        {
            // O índice único parcial: outra aba abriu uma operação do mesmo plug-in no meio.
            db.ChangeTracker.Clear();
            throw new RecusaDoPainel(409, new { operacao = await Aberta(c.PluginId, ct) is { } a ? Tela(a) : null });
        }

        if (op.Estado == EstadosDaOperacao.Preparando)
        {
            try
            {
                var p = await deployer.PrepararAsync(op.PluginId, ct);
                if (p.Recusa is not null) return await Terminar(op, etapas, "preparo", p.Recusa, ct);
                foreach (var e in p.Etapas) etapas.Add(new("banco: " + e.Nome, e.Estado, Agora, e.Detalhe));
                if (p.Etapas.FirstOrDefault(e => e.Estado != Etapas.Feita) is { } falha)
                    return await Terminar(op, etapas, "preparo", $"o banco parou em {falha.Nome}: {falha.Detalhe}", ct);
            }
            catch (DeployerException e) { return await Terminar(op, etapas, "preparo", e.Message, ct); }
            Mudar(op, etapas, EstadosDaOperacao.PedindoPr, null);
            await db.SaveChangesAsync(ct);
        }

        try
        {
            // Uma nova tentativa adota o PR que já está aberto para o plug-in, em vez de abrir outro.
            if (await github.PrAbertoDoPluginAsync(op.PluginId, ct) is { } pr)
            {
                op.PrNumero = pr;
                Mudar(op, etapas, EstadosDaOperacao.PrAberto, $"PR #{pr} já estava aberto");
            }
            else
            {
                await github.DispararAsync(op.Id, op.PluginId, Acoes.DoWorkflow(op.Acao), op.Versao, op.VersaoAntes, ct);
                etapas.Add(new("workflow", Etapas.Feita, Agora));
                op.Etapas = JsonSerializer.Serialize(etapas, Json);
            }
        }
        catch (GithubException e) { return await Terminar(op, etapas, "workflow", e.Message, ct); }
        await db.SaveChangesAsync(ct);
        return Tela(op);
    }

    private async Task<OperacaoNaTela> Terminar(OperacaoDoPainel op, List<EtapaDaOperacao> etapas, string onde, string motivo, CancellationToken ct)
    {
        etapas.Add(new(onde, Etapas.Falhou, Agora, TransicoesDaOperacao.Curto(motivo)));
        Mudar(op, etapas, EstadosDaOperacao.Falhou, null);
        await db.SaveChangesAsync(ct);
        return Tela(op);
    }

    private void Mudar(OperacaoDoPainel op, List<EtapaDaOperacao> etapas, string estado, string? motivo)
    {
        if (op.Estado != estado) etapas.Add(new(estado, EstadosDaOperacao.Final(estado) && estado != EstadosDaOperacao.Concluida ? Etapas.Falhou : Etapas.Feita, Agora, motivo));
        op.Estado = estado;
        op.Etapas = JsonSerializer.Serialize(etapas, Json);
        op.AtualizadaEm = Agora;
        if (EstadosDaOperacao.Final(estado)) op.ConcluidaEm ??= Agora;
    }

    /// <summary>Lê o PR e o deployer, aplica a transição e grava se mudou.</summary>
    public async Task<OperacaoNaTela> Atualizar(OperacaoDoPainel op, CancellationToken ct)
    {
        if (op.ConcluidaEm is not null) return Tela(op);
        PrDoPainel? pr = null;
        if (op.Estado is EstadosDaOperacao.PedindoPr or EstadosDaOperacao.PrAberto && github.Ligado)
            try { pr = await github.PrDaOperacaoAsync(op.Id, ct); }
            catch (GithubException e) { log.LogWarning("Painel: PR da operação {Op}: {Motivo}", op.Id, e.Message); }
        var noDeployer = op.Estado == EstadosDaOperacao.AguardandoDeploy ? (await Estados(ct)).GetValueOrDefault(op.PluginId) : null;
        var a = TransicoesDaOperacao.Proximo(op, Agora, new SituacaoLida(pr, noDeployer));
        if (a.Estado == op.Estado && a.PrNumero == op.PrNumero) return Tela(op);
        var etapas = JsonSerializer.Deserialize<List<EtapaDaOperacao>>(op.Etapas, Json) ?? [];
        op.PrNumero = a.PrNumero ?? op.PrNumero;
        if (a.Estado != op.Estado) Mudar(op, etapas, a.Estado, a.Motivo);
        await db.SaveChangesAsync(ct);
        return Tela(op);
    }

    public async Task<OperacaoNaTela?> Obter(string id, CancellationToken ct) =>
        await db.OperacoesDoPainel.FirstOrDefaultAsync(o => o.Id == id, ct) is { } op ? await Atualizar(op, ct) : null;

    /// <summary>Mais novas primeiro (até 50). As abertas são atualizadas na leitura.</summary>
    public async Task<List<OperacaoNaTela>> Listar(string? pluginId, int limite, CancellationToken ct)
    {
        var q = db.OperacoesDoPainel.AsQueryable();
        if (!string.IsNullOrEmpty(pluginId)) q = q.Where(o => o.PluginId == pluginId);
        var ops = await q.OrderByDescending(o => o.CriadaEm).Take(Math.Clamp(limite, 1, 50)).ToListAsync(ct);
        var l = new List<OperacaoNaTela>();
        foreach (var op in ops) l.Add(await Atualizar(op, ct));
        return l;
    }

    private Task<OperacaoDoPainel?> Aberta(string id, CancellationToken ct) =>
        db.OperacoesDoPainel.AsNoTracking().FirstOrDefaultAsync(o => o.PluginId == id && o.ConcluidaEm == null, ct);

    public OperacaoNaTela Tela(OperacaoDoPainel op) => new(op.Id, op.PluginId, op.Acao, op.Versao, op.VersaoAntes, op.Estado,
        JsonSerializer.Deserialize<List<EtapaDaOperacao>>(op.Etapas, Json) ?? [], op.PrNumero,
        op.PrNumero is { } n ? $"https://github.com/{_o.Dono}/{_o.RepositorioNucleo}/pull/{n}" : null,
        op.CriadaEm, op.AtualizadaEm, op.ConcluidaEm);

    private async Task<(string Texto, List<LinhaDoLock> Linhas)> Registro(CancellationToken ct)
    {
        var arq = AgenteNucleoEndpoints.ArquivoLock(plugins.Value);
        try
        {
            var t = File.Exists(arq) ? await File.ReadAllTextAsync(arq, ct) : throw new IOException("sem registro");
            return (t, ListaDoPainel.LerLock(t));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new RecusaDoPainel(503, new { falta = "o registro (plugins.lock) para leitura" });
        }
    }

    /// <summary>A linha do id como está no arquivo (ligada ganha da comentada); nula se não há.</summary>
    private static string? LinhaCrua(string texto, string id)
    {
        string? comentada = null;
        foreach (var bruta in texto.Split('\n'))
        {
            var t = bruta.TrimEnd('\r');
            var semComentario = t.TrimStart('#').TrimStart();
            if (!semComentario.StartsWith(id + ":", StringComparison.Ordinal)) continue;
            if (!t.TrimStart().StartsWith('#')) return t;
            comentada ??= t;
        }
        return comentada;
    }

    private async Task<Dictionary<string, EstadoDoDeployer>> Estados(CancellationToken ct)
    {
        try
        {
            var arq = plugins.Value.Estado;
            return File.Exists(arq) ? JsonSerializer.Deserialize<Dictionary<string, EstadoDoDeployer>>(await File.ReadAllTextAsync(arq, ct), Json) ?? [] : [];
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { return []; }
    }
}
