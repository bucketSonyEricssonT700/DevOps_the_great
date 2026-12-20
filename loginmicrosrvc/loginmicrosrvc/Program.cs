using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.Tokens;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddNpgsqlDataSource(
    builder.Configuration.GetConnectionString("Default")!
);

var jwtKey = builder.Configuration["Jwt:Key"]
    ?? throw new InvalidOperationException("Jwt:Key не задан");

var jwtIssuer = builder.Configuration["Jwt:Issuer"]
    ?? throw new InvalidOperationException("Jwt:Issuer не задан");

var app = builder.Build();

var db = app.Services.GetRequiredService<NpgsqlDataSource>();

await using (var command = db.CreateCommand("""
    CREATE TABLE IF NOT EXISTS users (
        id SERIAL PRIMARY KEY,
        login TEXT UNIQUE NOT NULL,
        name TEXT NOT NULL,
        password_hash TEXT NOT NULL,
        role TEXT NOT NULL DEFAULT 'user'
    )
    """))
{
    await command.ExecuteNonQueryAsync();
}

string CreateToken(Account user)
{
    var claims = new[]
    {
        new Claim("sub", user.Id.ToString()),
        new Claim("login", user.Login),
        new Claim("role", user.Role)
    };

    var key = new SymmetricSecurityKey(
        Encoding.UTF8.GetBytes(jwtKey));

    var credentials = new SigningCredentials(
        key,
        SecurityAlgorithms.HmacSha256);

    var token = new JwtSecurityToken(
        issuer: jwtIssuer,
        audience: "support-api",
        claims: claims,
        expires: DateTime.UtcNow.AddHours(2),
        signingCredentials: credentials);

    return new JwtSecurityTokenHandler().WriteToken(token);
}

app.MapPost("/auth/register", async (
    RegisterRequest input,
    NpgsqlDataSource database) =>
{
    var hasher = new PasswordHasher<Account>();

    var account = new Account
    {
        Login = input.Login,
        Name = input.Name,
        Role = "user"
    };

    account.PasswordHash = hasher.HashPassword(
        account,
        input.Password);

    try
    {
        await using var command = database.CreateCommand("""
            INSERT INTO users
                (login, name, password_hash, role)
            VALUES
                ($1, $2, $3, $4)
            """);

        command.Parameters.AddWithValue(account.Login);
        command.Parameters.AddWithValue(account.Name);
        command.Parameters.AddWithValue(account.PasswordHash);
        command.Parameters.AddWithValue(account.Role);

        await command.ExecuteNonQueryAsync();

        return Results.Created(
            $"/users/{account.Login}",
            new
            {
                account.Login,
                account.Name,
                account.Role
            });
    }
    catch (PostgresException ex) when (ex.SqlState == "23505")
    {
        return Results.BadRequest("Такой логин уже занят");
    }
});

app.MapPost("/auth/login", async (
    LoginRequest input,
    NpgsqlDataSource database) =>
{
    await using var command = database.CreateCommand("""
        SELECT id, login, name, password_hash, role
        FROM users
        WHERE login = $1
        """);

    command.Parameters.AddWithValue(input.Login);

    await using var reader = await command.ExecuteReaderAsync();

    if (!await reader.ReadAsync())
        return Results.Unauthorized();

    var account = new Account
    {
        Id = reader.GetInt32(reader.GetOrdinal("id")),
        Login = reader.GetString(reader.GetOrdinal("login")),
        Name = reader.GetString(reader.GetOrdinal("name")),
        PasswordHash = reader.GetString(
            reader.GetOrdinal("password_hash")),
        Role = reader.GetString(reader.GetOrdinal("role"))
    };

    var hasher = new PasswordHasher<Account>();

    var passwordResult = hasher.VerifyHashedPassword(
        account,
        account.PasswordHash,
        input.Password);

    if (passwordResult == PasswordVerificationResult.Failed)
        return Results.Unauthorized();

    var token = CreateToken(account);

    return Results.Ok(new
    {
        token,
        account.Login,
        account.Name,
        account.Role
    });
});

app.Run();

public sealed class Account
{
    public int Id { get; set; }
    public string Login { get; set; } = "";
    public string Name { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string Role { get; set; } = "";
}

public sealed record RegisterRequest(
    string Login,
    string Name,
    string Password
);

public sealed record LoginRequest(
    string Login,
    string Password
);