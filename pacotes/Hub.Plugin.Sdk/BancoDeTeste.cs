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

    /// <summary>
    /// Cria o banco com a tabela <c>users</c> só com o <c>Id</c>, como o plug-in a vê no hub (lá ela é do núcleo, pelo
    /// <c>search_path</c>): o bastante para as chaves estrangeiras de <see cref="Dados.ReferenciarUsuarios"/>.
    /// </summary>
    public string CriarComUsuarios()
    {
        var c = Criar();
        Executar("CREATE TABLE IF NOT EXISTS users (\"Id\" text NOT NULL PRIMARY KEY)");
        return c;
    }

    /// <summary>Apaga o banco quando o processo dos testes termina (para uma fábrica estática, que nunca é descartada).</summary>
    public BancoDeTeste ApagarAoSair()
    {
        AppDomain.CurrentDomain.ProcessExit += (_, _) => { try { Dispose(); } catch (NpgsqlException) { } };
        return this;
    }

    /// <summary>Usuário novo em <c>users</c> (a de <see cref="CriarComUsuarios"/>), com o id devolvido.</summary>
    public string NovoUsuario()
    {
        var id = Guid.NewGuid().ToString();
        Executar("INSERT INTO users (\"Id\") VALUES (@p0)", id);
        return id;
    }

    /// <summary>Roda um comando com parâmetros <c>@p0</c>, <c>@p1</c>... e devolve as linhas afetadas.</summary>
    public int Executar(string sql, params object?[] parametros)
    {
        using var c = new NpgsqlConnection(Criar());
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        for (var i = 0; i < parametros.Length; i++) cmd.Parameters.AddWithValue("p" + i, parametros[i] ?? DBNull.Value);
        return cmd.ExecuteNonQuery();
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
