using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Notas.Api.Auth;
using Notas.Api.Data;
using Notas.Api.Services.Plugins;

namespace Notas.Api.Endpoints;

/// <summary>Assistente no WhatsApp (spec 041): seção "Whatsapp".</summary>
public class WhatsappOptions
{
    public const string SectionName = "Whatsapp";

    /// <summary>E-mail do dono (HUB_WHATSAPP_DONO): em nome de quem a sessão é emitida. Vazio = conversa desligada.</summary>
    public string Dono { get; set; } = "";
}

/// <summary>
/// <c>POST /api/core/whatsapp/sessao</c> (contracts/nucleo-whatsapp.md). A mensagem da Meta não traz login: o plug-in
/// <c>whatsapp</c> troca o segredo de serviço por tokens de 5 min do dono fixado aqui, um por audiência de uma lista
/// fechada. O plug-in não escolhe usuário nem audiência; a Anotação nunca entra.
/// </summary>
public static class WhatsappNucleoEndpoints
{
    public const string Plugin = "whatsapp";
    public static readonly string[] AudienciasDoWhatsapp = ["whatsapp", "financas", "tarefas", "cerebro"];
    public static readonly TimeSpan Validade = TimeSpan.FromMinutes(5);
    private const int PedidosPorMinuto = 30;

    private static readonly Lock Trava = new();
    private static DateTime _janela = DateTime.MinValue;
    private static int _pedidos;

    public static void MapWhatsappNucleoEndpoints(this WebApplication app)
    {
        app.MapPost("/api/core/whatsapp/sessao", async (HttpRequest r, AppDbContext db, TokenService tokens,
            IOptions<WhatsappOptions> opcoes, IOptions<PluginsOptions> plugins, CancellationToken ct) =>
        {
            if (await OAuthNucleoEndpoints.PluginDoServico(r, db) != Plugin) return Results.Unauthorized();
            if (!DentroDoLimite(DateTime.UtcNow)) return Results.StatusCode(StatusCodes.Status429TooManyRequests);

            var email = opcoes.Value.Dono.Trim().ToLowerInvariant();
            if (email.Length == 0) return Results.NotFound();
            var dono = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Email.ToLower() == email, ct);
            if (dono is null) return Results.NotFound();

            var arquivo = AgenteNucleoEndpoints.ArquivoLock(plugins.Value);
            var ligados = AgenteNucleoEndpoints.IdsLigados(File.Exists(arquivo) ? await File.ReadAllTextAsync(arquivo, ct) : "");
            var expira = DateTime.UtcNow.Add(Validade);
            var emitidos = AudienciasDoWhatsapp.Where(ligados.Contains)
                .ToDictionary(a => a, a => tokens.CreateAccessToken(dono.Id, dono.Email, a, Validade));
            return Results.Ok(new { usuario = dono.Id, expiraEm = expira, tokens = emitidos });
        });
    }

    /// <summary>Janela fixa de 1 min para o processo todo: só existe um plug-in que chega aqui.</summary>
    private static bool DentroDoLimite(DateTime agora)
    {
        lock (Trava)
        {
            if (agora - _janela >= TimeSpan.FromMinutes(1)) (_janela, _pedidos) = (agora, 0);
            return ++_pedidos <= PedidosPorMinuto;
        }
    }
}
