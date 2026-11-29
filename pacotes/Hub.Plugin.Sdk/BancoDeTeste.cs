using Npgsql;

namespace Hub.Plugin;

/// <summary>
/// Para os testes do núcleo e dos plug-ins: um banco novo e exclusivo no Postgres de teste (spec 038), apagado no fim.
/// O servidor vem de <c>HUB_PG_TESTE</c> (a CI liga um <c>postgres:17-alpine</c>); sem ela, o Postgres local de
/// <c>docker run -d -e POSTGRES_PASSWORD=teste -p 5432:5432 postgres:17-alpine</c>.
/// </summary>
public sealed class BancoDeTeste : IDisposable
{
    public static readonly string Servidor = Environment.GetEnvironmentVariable("HUB_PG_TESTE") is { Length: > 0 } s
        ? s
        : "Host=localhost;Port=5432;Username=postgres;Password=teste;Database=postgres";

    private readonly string _nome = $"t_{Guid.NewGuid():N}";
    private bool _criado;

    /// <summary>A connection string do banco exclusivo (sem pool, para o DROP no fim não esperar conexão parada).</summary>
    public string Conexao => new NpgsqlConnectionStringBuilder(Servidor) { Database = _nome, Pooling = false }.ConnectionString;

    /// <summary>Cria o banco na primeira chamada.</summary>
    public string Criar()
    {
        if (!_criado)
        {
            ComoAdmin($"CREATE DATABASE \"{_nome}\"");
            _criado = true;
        }
        return Conexao;
    }

    public object? Escalar(string sql)
    {
        using var c = new NpgsqlConnection(Criar());
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        return cmd.ExecuteScalar();
    }

    public List<string> Lista(string sql)
    {
        using var c = new NpgsqlConnection(Criar());
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        using var r = cmd.ExecuteReader();
        var l = new List<string>();
        while (r.Read()) l.Add(r.GetString(0));
        return l;
    }

    private static void ComoAdmin(string sql)
    {
        using var c = new NpgsqlConnection(Servidor);
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    public void Dispose()
    {
        if (_criado) ComoAdmin($"DROP DATABASE IF EXISTS \"{_nome}\" WITH (FORCE)");
        _criado = false;
    }
}
