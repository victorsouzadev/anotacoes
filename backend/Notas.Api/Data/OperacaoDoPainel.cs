namespace Notas.Api.Data;

/// <summary>
/// Uma operação do painel de plug-ins (spec 040, data-model.md): pôr no ar, atualizar, voltar, desligar ou religar um
/// plug-in, do preparo do banco até o deploy. Linha de <c>core_plugins_operacoes</c> (dono: núcleo). Nenhum campo guarda
/// senha, conexão ou token.
/// </summary>
public class OperacaoDoPainel
{
    /// <summary>UUID; vira o nome da branch <c>painel/&lt;Id&gt;</c>.</summary>
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string PluginId { get; set; } = "";
    /// <summary><c>por-no-ar</c>, <c>atualizar</c>, <c>voltar</c>, <c>desligar</c> ou <c>religar</c>.</summary>
    public string Acao { get; set; } = "";
    /// <summary>Sempre <c>ghcr.io/&lt;dono&gt;/hub-&lt;PluginId&gt;</c>.</summary>
    public string Imagem { get; set; } = "";
    /// <summary>7 hexadecimais; nula só em <c>desligar</c>.</summary>
    public string? Versao { get; set; }
    /// <summary>Versão no registro na hora da revisão.</summary>
    public string? VersaoAntes { get; set; }
    /// <summary>Usuário do núcleo que pediu; nunca vai ao GitHub.</summary>
    public string AutorId { get; set; } = "";
    public string Estado { get; set; } = "";
    /// <summary>JSON: lista de <c>{ nome, estado, em, motivo }</c>, com o motivo já limpo.</summary>
    public string Etapas { get; set; } = "[]";
    public int? PrNumero { get; set; }
    public DateTime CriadaEm { get; set; }
    public DateTime AtualizadaEm { get; set; }
    /// <summary>Nula = operação aberta (uma por plug-in, pelo índice único parcial).</summary>
    public DateTime? ConcluidaEm { get; set; }
}
