using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Notas.Api.Tests;

/// <summary>
/// Sobe a API inteira (Program.cs) num host in-memory, contra um banco exclusivo desta instância no Postgres de teste
/// (<see cref="Hub.Plugin.BancoDeTeste"/>) — mesmo caminho de código de produção, sem mocks.
/// </summary>
public class TasksApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly Hub.Plugin.BancoDeTeste _banco = new();
    private readonly string _chaves = Path.Combine(Path.GetTempPath(), $"notas-tests-{Guid.NewGuid():N}.chaves");

    /// <summary>A connection string que a API recebe.</summary>
    public string Conexao => _banco.Conexao;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("JWT_SECRET", "test-secret-key-for-integration-tests-only-0123456789");
        builder.UseSetting("ConnectionStrings:Db", _banco.Criar());
        builder.UseSetting("Core:Chaves", _chaves);
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public new Task DisposeAsync()
    {
        base.Dispose();
        _banco.Dispose();
        if (Directory.Exists(_chaves)) Directory.Delete(_chaves, true);
        return Task.CompletedTask;
    }
}
