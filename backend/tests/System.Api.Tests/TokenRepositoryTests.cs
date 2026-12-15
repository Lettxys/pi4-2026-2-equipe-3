using Microsoft.EntityFrameworkCore;
using System.Api.Models;
using System.Api.Repositories;

namespace System.Api.Tests;

[Collection("Banco de teste")]
public sealed class TokenRepositoryTests(DatabaseFixture fixture) : DatabaseTest(fixture)
{
    [Fact]
    public async Task TestTokenRevogado()
    {
        var revogados = new TokenRevogadoRepository(Db);
        revogados.Add(new TokenRevogado { Jti = "jti-1", ExpiraEm = DateTime.UtcNow.AddHours(1) });
        await revogados.SaveChangesAsync(default);

        Assert.True(await revogados.ExistsAsync("jti-1", default));
        Assert.False(await revogados.ExistsAsync("jti-2", default));
    }

    [Fact]
    public async Task TestRevogadosVencidos()
    {
        await SaveAsync(new TokenRevogado { Jti = "vencido", ExpiraEm = DateTime.UtcNow.AddMinutes(-1) });
        await SaveAsync(new TokenRevogado { Jti = "valido", ExpiraEm = DateTime.UtcNow.AddMinutes(30) });
        var revogados = new TokenRevogadoRepository(Db);

        await revogados.RemoveExpiredAsync(DateTime.UtcNow, default);
        await revogados.SaveChangesAsync(default);

        Assert.Equal(["valido"], await Db.TokensRevogados.Select(t => t.Jti).ToListAsync());
    }
}
