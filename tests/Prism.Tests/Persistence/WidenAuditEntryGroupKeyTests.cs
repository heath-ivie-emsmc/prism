using Microsoft.EntityFrameworkCore.Migrations;
using Prism.Infrastructure.Persistence.Migrations;

namespace Prism.Tests.Persistence;

public sealed class WidenAuditEntryGroupKeyTests
{
    [Fact]
    public void Reverting_it_fails_before_any_operation_and_says_why()
    {
        var builder = new MigrationBuilder("Npgsql.EntityFrameworkCore.PostgreSQL");

        NotSupportedException error = Assert.Throws<NotSupportedException>(() => new Reverting().RevertInto(builder));

        Assert.Contains("one-way", error.Message, StringComparison.Ordinal);
        Assert.Contains("append-only", error.Message, StringComparison.Ordinal);
        Assert.Empty(builder.Operations);
    }

    private sealed class Reverting : WidenAuditEntryGroupKey
    {
        public void RevertInto(MigrationBuilder builder) => Down(builder);
    }
}
