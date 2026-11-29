namespace Notas.Api.Dtos;

/// <summary>Pedido de autorização do aparelho no login (spec 043). Sem ele, a resposta é a de sempre.</summary>
public record AparelhoPedido(string? Tipo, string? Nome);
public record AparelhoDto(string Id, string Nome, string Tipo);
public record RegisterRequest(string Email, string Password, AparelhoPedido? Aparelho = null);
public record LoginRequest(string Email, string Password, AparelhoPedido? Aparelho = null);
public record RefreshRequest(string? RefreshToken, string? DeviceToken = null);
public record AparelhoRequest(string? DeviceToken);
public record AuthResponse(string AccessToken, string RefreshToken, UserDto User)
{
    /// <summary>Credencial do aparelho: só vem no login que pediu, uma única vez.</summary>
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? DeviceToken { get; init; }

    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public AparelhoDto? Aparelho { get; init; }
}
public record UserDto(string Id, string Email);
