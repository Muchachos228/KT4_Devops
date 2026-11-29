using System.Text.Encodings.Web;
using System.Text.Unicode;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Encoder = JavaScriptEncoder.Create(UnicodeRanges.All));

var connectionString = builder.Configuration["CONNECTION_STRING"]
    ?? throw new InvalidOperationException("Set the CONNECTION_STRING environment variable.");
builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));

var app = builder.Build();
var dataSource = app.Services.GetRequiredService<NpgsqlDataSource>();
await using (var command = dataSource.CreateCommand("""
    CREATE TABLE IF NOT EXISTS appointments (
        id SERIAL PRIMARY KEY,
        slot TEXT NOT NULL,
        confirmed BOOLEAN NOT NULL DEFAULT FALSE
    )
    """))
{
    await command.ExecuteNonQueryAsync();
}

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

app.MapGet("/appointments", async (NpgsqlDataSource db, CancellationToken cancellationToken) =>
{
    var appointments = new List<Appointment>();
    await using var command = db.CreateCommand("SELECT id, slot, confirmed FROM appointments ORDER BY id");
    await using var reader = await command.ExecuteReaderAsync(cancellationToken);
    while (await reader.ReadAsync(cancellationToken))
    {
        appointments.Add(ReadAppointment(reader));
    }

    return Results.Ok(appointments);
});

app.MapGet("/appointments/{id:int}", async (int id, NpgsqlDataSource db, CancellationToken cancellationToken) =>
{
    await using var command = db.CreateCommand("SELECT id, slot, confirmed FROM appointments WHERE id = $1");
    command.Parameters.AddWithValue(id);
    await using var reader = await command.ExecuteReaderAsync(cancellationToken);
    return await reader.ReadAsync(cancellationToken)
        ? Results.Ok(ReadAppointment(reader))
        : Results.NotFound();
});

app.MapPost("/appointments", async (AppointmentInput input, NpgsqlDataSource db, CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(input.Slot) || input.Slot.Contains('\0'))
    {
        return Results.BadRequest(new { error = "slot must contain non-blank text without null characters" });
    }

    await using var command = db.CreateCommand("INSERT INTO appointments (slot, confirmed) VALUES ($1, $2) RETURNING id");
    command.Parameters.AddWithValue(input.Slot);
    command.Parameters.AddWithValue(input.Confirmed);
    var id = (int)(await command.ExecuteScalarAsync(cancellationToken))!;
    return Results.Created($"/appointments/{id}", new Appointment(id, input.Slot, input.Confirmed));
});

app.MapPut("/appointments/{id:int}", async (int id, AppointmentInput input, NpgsqlDataSource db, CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(input.Slot) || input.Slot.Contains('\0'))
    {
        return Results.BadRequest(new { error = "slot must contain non-blank text without null characters" });
    }

    await using var command = db.CreateCommand("UPDATE appointments SET slot = $1, confirmed = $2 WHERE id = $3");
    command.Parameters.AddWithValue(input.Slot);
    command.Parameters.AddWithValue(input.Confirmed);
    command.Parameters.AddWithValue(id);
    var rows = await command.ExecuteNonQueryAsync(cancellationToken);
    return rows == 0 ? Results.NotFound() : Results.Ok(new Appointment(id, input.Slot, input.Confirmed));
});

app.MapDelete("/appointments/{id:int}", async (int id, NpgsqlDataSource db, CancellationToken cancellationToken) =>
{
    await using var command = db.CreateCommand("DELETE FROM appointments WHERE id = $1");
    command.Parameters.AddWithValue(id);
    var rows = await command.ExecuteNonQueryAsync(cancellationToken);
    return rows == 0 ? Results.NotFound() : Results.NoContent();
});

app.Run();

static Appointment ReadAppointment(NpgsqlDataReader reader) =>
    new(reader.GetInt32(0), reader.GetString(1), reader.GetBoolean(2));

record Appointment(int Id, string Slot, bool Confirmed);
record AppointmentInput(string? Slot, bool Confirmed);
