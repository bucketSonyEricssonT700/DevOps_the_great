using Npgsql;

public class WeatherForecast
{
    public DateOnly Date { get; set; }
    public int TemperatureC { get; set; }
    public int TemperatureF => 32 + (int)(TemperatureC / 0.5556);
    public string? Summary { get; set; }
}

public sealed record CreateRequest(string Text);


public class User
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Role { get; set; } = "user";
    public string Login { get; set; } = "";
    public string Password { get; set; } = "";

    public static async Task<List<User>> GetUsersAsync(NpgsqlDataSource dataSource)
    {
        var users = new List<User>();
        await using var command = dataSource.CreateCommand(
            "SELECT id, name, role, login FROM users ORDER BY id");
        await using var reader = await command.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            users.Add(new User
            {
                Id = reader.GetInt32(0),
                Name = reader.GetString(1),
                Role = reader.GetBoolean(2) ? "admin" : "user",
                Login = reader.GetString(3)
            });
        }

        return users;
    }

    public static async Task<User> CreateUserAsync(NpgsqlDataSource dataSource, User user)
    {
        await using var command = dataSource.CreateCommand("""
            INSERT INTO users (name, role, login, password)
            VALUES ($1, $2, $3, $4)
            RETURNING id
            """);
        command.Parameters.AddWithValue(user.Name);
        command.Parameters.AddWithValue(user.Role == "admin");
        command.Parameters.AddWithValue(user.Login);
        command.Parameters.AddWithValue(user.Password);

        user.Id = (int)(await command.ExecuteScalarAsync())!;
        user.Password = "";
        return user;
    }
}

public class Message
{
    public int MessId { get; set; }
    public string Text { get; set; } = "";
    public DateTime Time { get; set; }
    public string Author { get; set; } = "";
    public int ReqId { get; set; }
}

public class Ticket
{
    public int ReqId { get; set; }
    public string? Status { get; set; }
    public DateTime? Time { get; set; }
    public string Text { get; set; } = "";
    public string UserLogin { get; set; } = "";
    public List<Message> Messages { get; set; } = new();

    public static async Task<List<Ticket>> GetTicketsAsync(NpgsqlDataSource dataSource)
    {
        var tickets = new List<Ticket>();
        await using var command = dataSource.CreateCommand("""
            SELECT reqid, status, time, text, userlogin
            FROM tickets
            ORDER BY reqid
            """);
        await using var reader = await command.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            tickets.Add(ReadTicket(reader));
        }

        return tickets;
    }

    public static async Task<Ticket?> GetTicketAsync(
        NpgsqlDataSource dataSource, int id)
    {
        await using var command = dataSource.CreateCommand("""
            SELECT reqid, status, time, text, userlogin
            FROM tickets
            WHERE reqid = $1
            """);
        command.Parameters.AddWithValue(id);

        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
            return null;

        var ticket = ReadTicket(reader);
        await reader.CloseAsync();

        await using var messagesCommand = dataSource.CreateCommand("""
            SELECT messid, text, time, author, reqid
            FROM messages
            WHERE reqid = $1
            ORDER BY time
            """);
        messagesCommand.Parameters.AddWithValue(id);
        await using var messagesReader = await messagesCommand.ExecuteReaderAsync();

        while (await messagesReader.ReadAsync())
        {
            ticket.Messages.Add(new Message
            {
                MessId = messagesReader.GetInt32(0),
                Text = messagesReader.GetString(1),
                Time = messagesReader.GetDateTime(2),
                Author = messagesReader.GetString(3),
                ReqId = messagesReader.GetInt32(4)
            });
        }

        return ticket;
    }

    public static async Task<Ticket> CreateTicketAsync(
        NpgsqlDataSource dataSource, Ticket ticket)
    {
        await using var command = dataSource.CreateCommand("""
            INSERT INTO tickets (status, text, userlogin)
            VALUES ('new', $1, $2)
            RETURNING reqid, status, time, text, userlogin
            """);
        command.Parameters.AddWithValue(ticket.Text);
        command.Parameters.AddWithValue(ticket.UserLogin);

        await using var reader = await command.ExecuteReaderAsync();
        await reader.ReadAsync();
        return ReadTicket(reader);
    }

    public static async Task<bool> ChangeStatusAsync(
        NpgsqlDataSource dataSource, int id, string status)
    {
        await using var command = dataSource.CreateCommand(
            "UPDATE tickets SET status = $1 WHERE reqid = $2");
        command.Parameters.AddWithValue(status);
        command.Parameters.AddWithValue(id);
        return await command.ExecuteNonQueryAsync() > 0;
    }

    public static async Task<Message?> AddMessageAsync(
        NpgsqlDataSource dataSource, int ticketId, Message message)
    {
        await using var command = dataSource.CreateCommand("""
            INSERT INTO messages (text, author, reqid)
            SELECT $1, $2, reqid
            FROM tickets
            WHERE reqid = $3
            RETURNING messid, text, time, author, reqid
            """);
        command.Parameters.AddWithValue(message.Text);
        command.Parameters.AddWithValue(message.Author);
        command.Parameters.AddWithValue(ticketId);

        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
            return null;

        return new Message
        {
            MessId = reader.GetInt32(0),
            Text = reader.GetString(1),
            Time = reader.GetDateTime(2),
            Author = reader.GetString(3),
            ReqId = reader.GetInt32(4)
        };
    }

    private static Ticket ReadTicket(NpgsqlDataReader reader)
    {
        return new Ticket
        {
            ReqId = reader.GetInt32(0),
            Status = reader.IsDBNull(1) ? null : reader.GetString(1),
            Time = reader.IsDBNull(2) ? null : reader.GetDateTime(2),
            Text = reader.GetString(3),
            UserLogin = reader.GetString(4)
        };
    }
}
