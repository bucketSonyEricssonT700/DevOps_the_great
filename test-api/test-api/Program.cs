using System.Text.Json;
using Microsoft.AspNetCore.Http.Json;
using Npgsql;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using System.Security.Claims;
using System.Text;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<JsonOptions>(options =>
    options.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase);
builder.Services.AddOpenApi();
builder.Services.AddNpgsqlDataSource(
    builder.Configuration.GetConnectionString("Default")
        ?? "Host=localhost;Port=5432;Database=support;Username=postgres;Password=postgres");

var jwtKey = builder.Configuration["Jwt:Key"]
    ?? throw new InvalidOperationException("Jwt:Key не задан");

var jwtIssuer = builder.Configuration["Jwt:Issuer"]
    ?? throw new InvalidOperationException("Jwt:Issuer не задан");

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
.AddJwtBearer(options =>
{
    options.MapInboundClaims = false;

    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuerSigningKey = true,

        IssuerSigningKey = new SymmetricSecurityKey(
            Encoding.UTF8.GetBytes(jwtKey)),

        ValidateIssuer = true,
        ValidIssuer = jwtIssuer,

        ValidateAudience = true,
        ValidAudience = "support-api",

        ValidateLifetime = true,

        NameClaimType = "login",
        RoleClaimType = "role"
    };
});


var app = builder.Build();
var dataSource = app.Services.GetRequiredService<NpgsqlDataSource>();
await DatabaseInitializer.InitializeAsync(dataSource, app.Logger);

app.MapOpenApi();

app.MapGet("/api/health", async (NpgsqlDataSource db) =>
{
    await using var command = db.CreateCommand("SELECT 1");
    await command.ExecuteScalarAsync();
    return Results.Ok(new { status = "ok", database = true });
});

app.MapGet("/api/users", async (NpgsqlDataSource db) =>
    Results.Ok(await User.GetUsersAsync(db)));

app.MapPost("/api/users", async (User user, NpgsqlDataSource db) =>
{
    var errors = new List<string>();
    if (string.IsNullOrWhiteSpace(user.Name)) errors.Add("Имя отсутствует");
    if (string.IsNullOrWhiteSpace(user.Login)) errors.Add("Логин отсутствует");
    if (user.Role is not ("user" or "admin")) errors.Add("Роль должна быть user или admin");

    if (errors.Count > 0)
        return Results.BadRequest(new { errors });

    try
    {
        var created = await User.CreateUserAsync(db, user);
        return Results.Created($"/api/users/{created.Id}", created);
    }
    catch (PostgresException ex) when (ex.SqlState == "23505")
    {
        return Results.Conflict(new { message = "Такой логин уже существует" });
    }
});

app.MapGet("/api/tickets", async (NpgsqlDataSource db) =>
    Results.Ok(await Ticket.GetTicketsAsync(db)));

app.MapGet("/api/tickets/{id:int}", async (int id, NpgsqlDataSource db) =>
{
    var ticket = await Ticket.GetTicketAsync(db, id);
    return ticket is null ? Results.NotFound() : Results.Ok(ticket);
});

app.MapPost("/api/tickets", async (Ticket ticket, NpgsqlDataSource db) =>
{
    if (string.IsNullOrWhiteSpace(ticket.UserLogin) || string.IsNullOrWhiteSpace(ticket.Text))
        return Results.BadRequest(new { message = "UserLogin и Text обязательны" });

    var created = await Ticket.CreateTicketAsync(db, ticket);
    return Results.Created($"/api/tickets/{created.ReqId}", created);
});

app.MapPut("/api/tickets/{id:int}/status", async (int id, Ticket ticket, NpgsqlDataSource db) =>
{
    if (ticket.Status is not ("new" or "in_progress" or "closed"))
        return Results.BadRequest(new { message = "возможные значения: new, in_progress или closed" });

    var updated = await Ticket.ChangeStatusAsync(db, id, ticket.Status);
    return updated ? Results.NoContent() : Results.NotFound();
});

app.MapGet("/api/tickets/{id:int}/messages", async (int id, NpgsqlDataSource db) =>
{
    var ticket = await Ticket.GetTicketAsync(db, id);
    return ticket is null ? Results.NotFound() : Results.Ok(ticket.Messages);
});

app.MapPost("/api/tickets/{id:int}/messages", async (int id, Message message, NpgsqlDataSource db) =>
{
    if (string.IsNullOrWhiteSpace(message.Text) || string.IsNullOrWhiteSpace(message.Author))
        return Results.BadRequest(new { message = "Text и Author обязательны" });

    var created = await Ticket.AddMessageAsync(db, id, message);
    return created is null
        ? Results.NotFound()
        : Results.Created($"/api/tickets/{id}/messages", created);
});

app.MapPost("/api/auth/login", async (NpgsqlDataSource db) =>
{
    //
});

builder.Services.AddAuthorization();

app.MapPost("/api/requests", async (CreateRequest input, HttpContext http, NpgsqlDataSource db) =>
{
    var login = http.User.FindFirst("login")?.Value;

    if (login is null)
        return Results.Unauthorized();

    await using var command = db.CreateCommand("INSERT INTO requests (status, time, text, userlogin) VALUES ('new', CURRENT_TIMESTAMP, $1, $2) RETURNING reqid, status, time, text, userlogin");

    command.Parameters.AddWithValue(input.Text);
    command.Parameters.AddWithValue(login);

    await using var reader = await command.ExecuteReaderAsync();

    if (!await reader.ReadAsync())
        return Results.Problem("no ticket created, sosi");

    return Results.Created(
        $"/reauests/{reader.GetInt32(0)}",
        new
        {
            id = reader.GetInt32(0),
            status = reader.GetString(1),
            time = reader.GetDateTime(2),
            text = reader.GetString(3),
            userlogin = reader.GetString(4)
        });

})
.RequireAuthorization();

app.UseAuthentication();
app.UseAuthorization();

app.Run();

