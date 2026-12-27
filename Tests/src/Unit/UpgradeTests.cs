namespace Markwardt.Portal.Tests.Unit;

public sealed class UpgradeTests : IDisposable
{
    private readonly TempFolder folder = new();

    public void Dispose()
        => folder.Dispose();

    [Fact]
    public async Task ADatabaseOfAnEarlierPortalIsAddedTo()
    {
        Database database = new(folder.File("portal.db"));
        await using (SqliteConnection old = new($"Data Source={folder.File("portal.db")};Pooling=false"))
        {
            await old.OpenAsync();
            await using SqliteCommand create = old.CreateCommand();
            create.CommandText = "CREATE TABLE users(id TEXT PRIMARY KEY, email TEXT NOT NULL UNIQUE COLLATE NOCASE, password TEXT, disabled INTEGER NOT NULL DEFAULT 0, created INTEGER NOT NULL);INSERT INTO users VALUES('u1', 'u1@example.test', 'hash', 0, 0);";
            await create.ExecuteNonQueryAsync();
        }

        await database.Initialize();

        User user = (await new UserStore(database, TimeProvider.System).Find("u1"))!;
        Assert.Equal((string.Empty, false, true), (user.Name, user.IsVerified, user.IsActive));
    }
}
