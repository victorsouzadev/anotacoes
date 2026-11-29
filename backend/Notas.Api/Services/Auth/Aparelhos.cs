using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Notas.Api.Auth;
using Notas.Api.Data;

namespace Notas.Api.Services.Auth;

/// <summary>
/// Aparelho confiável (spec 043): o celular ou o computador onde a pessoa entrou com senha uma vez. Guarda só o hash
/// da credencial, que refaz a sessão sem senha até o aparelho ser revogado.
/// </summary>
public class Aparelho
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string UsuarioId { get; set; } = "";
    public string Nome { get; set; } = "";
    public string Tipo { get; set; } = Aparelhos.Navegador;
    public string Hash { get; set; } = "";
    public DateTime CriadoEm { get; set; }
    public DateTime? UltimoUso { get; set; }
    public DateTime? RevogadoEm { get; set; }

    /// <summary>HMAC do núcleo sobre Id, UsuarioId e Hash: linha gravada por fora não entra.</summary>
    public string? Selo { get; set; }
}

/// <summary>Nome inicial do aparelho a partir do User-Agent. É só um rótulo, que a pessoa pode trocar.</summary>
public static class NomeDeAparelho
{
    public const int Maximo = 60;

    public static string Deduzir(string? userAgent, string tipo)
    {
        var ua = userAgent ?? "";
        var sistema = Sistema(ua);
        var cliente = Cliente(ua);
        if (cliente is null) return sistema is null ? (tipo == Aparelhos.App ? "App" : "Navegador") : (tipo == Aparelhos.App ? $"App no {sistema}" : $"Navegador no {sistema}");
        return sistema is null ? cliente : $"{cliente} no {sistema}";
    }

    /// <summary>Nome informado pelo cliente ou pela pessoa: sem controle, sem espaços nas pontas, até 60 caracteres.</summary>
    public static string? Limpar(string? nome)
    {
        if (string.IsNullOrWhiteSpace(nome)) return null;
        var limpo = new string(nome.Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (limpo.Length == 0) return null;
        return limpo.Length > Maximo ? limpo[..Maximo].Trim() : limpo;
    }

    private static bool Tem(string ua, string trecho) => ua.Contains(trecho, StringComparison.OrdinalIgnoreCase);

    // A ordem importa: o Edge e o Opera também dizem "Chrome", e todo mundo diz "Safari".
    private static string? Cliente(string ua) =>
        Tem(ua, "Edg/") || Tem(ua, "EdgA/") || Tem(ua, "EdgiOS/") ? "Edge"
        : Tem(ua, "OPR/") ? "Opera"
        : Tem(ua, "SamsungBrowser/") ? "Samsung Internet"
        : Tem(ua, "Firefox/") || Tem(ua, "FxiOS/") ? "Firefox"
        : Tem(ua, "Chrome/") || Tem(ua, "CriOS/") ? "Chrome"
        : Tem(ua, "Safari/") ? "Safari"
        : null;

    private static string? Sistema(string ua) =>
        Tem(ua, "Android") ? "Android"
        : Tem(ua, "iPhone") ? "iPhone"
        : Tem(ua, "iPad") ? "iPad"
        : Tem(ua, "Windows") ? "Windows"
        : Tem(ua, "CrOS") ? "ChromeOS"
        : Tem(ua, "Mac OS X") || Tem(ua, "Macintosh") ? "Mac"
        : Tem(ua, "Linux") ? "Linux"
        : null;
}

public sealed class Aparelhos(AppDbContext db, ChavesDeAssinatura chaves, TimeProvider? relogio = null)
{
    public const string Navegador = "navegador";
    public const string App = "app";
    public const string Prefixo = "apr_";
    public const int MaximoPorConta = 20;

    /// <summary>Claim do token de acesso com o id do aparelho de onde a sessão nasceu.</summary>
    public const string Claim = "apr";

    /// <summary>Sem uso por este tempo, a autorização vence sozinha.</summary>
    public static readonly TimeSpan SemUso = TimeSpan.FromDays(365);

    private DateTime Agora => (relogio ?? TimeProvider.System).GetUtcNow().UtcDateTime;

    public static string SeloDe(ChavesDeAssinatura c, Aparelho a) => c.Selar("core_aparelhos", a.Id, a.UsuarioId, a.Hash);

    public static bool SeloConfere(ChavesDeAssinatura c, Aparelho a) => c.SeloConfere(a.Selo, "core_aparelhos", a.Id, a.UsuarioId, a.Hash);

    /// <summary>Os aparelhos que ainda entram: não revogados, com selo e usados no último ano.</summary>
    public async Task<List<Aparelho>> Ativos(string usuarioId)
    {
        var limite = Agora - SemUso;
        var linhas = await db.Aparelhos
            .Where(a => a.UsuarioId == usuarioId && a.RevogadoEm == null && (a.UltimoUso ?? a.CriadoEm) >= limite)
            .ToListAsync();
        return linhas.Where(a => SeloConfere(chaves, a)).OrderByDescending(a => a.UltimoUso ?? a.CriadoEm).ToList();
    }

    /// <summary>Autoriza um aparelho novo. A credencial só existe aqui, na volta; no banco fica o hash.</summary>
    public async Task<(Aparelho aparelho, string credencial)> Criar(string usuarioId, string? tipo, string? nome, string? userAgent)
    {
        var t = string.Equals(tipo, App, StringComparison.OrdinalIgnoreCase) ? App : Navegador;
        var ativos = await Ativos(usuarioId);
        // No limite, sai o que está há mais tempo sem uso.
        foreach (var velho in ativos.Skip(MaximoPorConta - 1)) await Revogar(velho);

        var credencial = Prefixo + Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var a = new Aparelho
        {
            UsuarioId = usuarioId,
            Tipo = t,
            Nome = NomeDeAparelho.Limpar(nome) ?? NomeDeAparelho.Deduzir(userAgent, t),
            Hash = TokenService.HashToken(credencial),
            CriadoEm = Agora,
            UltimoUso = Agora,
        };
        db.Aparelhos.Add(a);
        await db.SaveChangesAsync();
        return (a, credencial);
    }

    /// <summary>O aparelho dono da credencial, se ela ainda vale.</summary>
    public async Task<Aparelho?> Conferir(string? credencial)
    {
        if (string.IsNullOrEmpty(credencial) || !credencial.StartsWith(Prefixo, StringComparison.Ordinal)) return null;
        var hash = TokenService.HashToken(credencial);
        var a = await db.Aparelhos.FirstOrDefaultAsync(x => x.Hash == hash);
        if (a is null || a.RevogadoEm is not null || !SeloConfere(chaves, a)) return null;
        if ((a.UltimoUso ?? a.CriadoEm) < Agora - SemUso) return null;
        return a;
    }

    public Task Usado(string aparelhoId) =>
        db.Aparelhos.Where(a => a.Id == aparelhoId && a.RevogadoEm == null)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.UltimoUso, Agora));

    /// <summary>
    /// Revoga e encerra as sessões nascidas do aparelho. O hash é trocado: desfazer a revogação direto no banco
    /// não devolve o acesso a quem tem a credencial.
    /// </summary>
    public async Task Revogar(Aparelho a)
    {
        var agora = Agora;
        a.RevogadoEm = agora;
        a.Hash = "revogado:" + a.Id;
        await db.RefreshTokens.Where(t => t.AparelhoId == a.Id && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, agora));
        await db.SaveChangesAsync();
    }
}
