using Npgsql;

public static class DatabaseInitializer
{
    private const string Schema = """
        CREATE TABLE IF NOT EXISTS users (
            id SERIAL PRIMARY KEY,
            name TEXT NOT NULL,
            role BOOLEAN NOT NULL DEFAULT FALSE,
            login TEXT UNIQUE NOT NULL,
            password TEXT NOT NULL DEFAULT ''
        );

        ALTER TABLE users ADD COLUMN IF NOT EXISTS id SERIAL;
        ALTER TABLE users ADD COLUMN IF NOT EXISTS password TEXT NOT NULL DEFAULT '';

        DO $$
        BEGIN
            IF to_regclass('requests') IS NOT NULL
               AND to_regclass('tickets') IS NULL THEN
                ALTER TABLE requests RENAME TO tickets;
            END IF;
        END $$;

        CREATE TABLE IF NOT EXISTS tickets (
            reqId SERIAL PRIMARY KEY,
            status TEXT NOT NULL DEFAULT 'new',
            time TIMESTAMPTZ NOT NULL DEFAULT NOW(),
            text TEXT NOT NULL,
            userLogin TEXT NOT NULL
        );

        CREATE TABLE IF NOT EXISTS messages (
            messId SERIAL PRIMARY KEY,
            text TEXT NOT NULL,
            time TIMESTAMPTZ NOT NULL DEFAULT NOW(),
            author TEXT NOT NULL,
            reqId INT NOT NULL REFERENCES tickets(reqId) ON DELETE CASCADE
        );

        CREATE INDEX IF NOT EXISTS ix_tickets_userLogin ON tickets(userLogin);
        CREATE INDEX IF NOT EXISTS ix_tickets_status ON tickets(status);
        CREATE INDEX IF NOT EXISTS ix_messages_reqId ON messages(reqId);
        """;

    public static async Task InitializeAsync(NpgsqlDataSource dataSource, ILogger logger)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await using var command = dataSource.CreateCommand(Schema);
                await command.ExecuteNonQueryAsync();
                logger.LogInformation("База данных инициализирована");
                return;
            }
            catch (NpgsqlException) when (attempt < 20)
            {
                logger.LogWarning($"PostgreSQL пока недоступен, повтор {attempt}/20");
                await Task.Delay(TimeSpan.FromSeconds(2));
            }
        }
    }
}
