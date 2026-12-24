using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace SkinAuto.Client.Infrastructure.Persistence;

public sealed class ClientDbContextFactory : IDesignTimeDbContextFactory<ClientDbContext>
{
    public ClientDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<ClientDbContext>()
            .UseSqlite("Data Source=skinauto-designtime.db")
            .Options;

        return new ClientDbContext(options);
    }
}