using Npgsql;

var builder = WebApplication.CreateBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("Checks")
    ?? throw new InvalidOperationException("ConnectionStrings__Checks is required.");
builder.Services.AddSingleton(NpgsqlDataSource.Create(connectionString));
var app = builder.Build();
var db = app.Services.GetRequiredService<NpgsqlDataSource>();
await using (var cmd = db.CreateCommand("""
    CREATE TABLE IF NOT EXISTS relay_checks (
        id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
        title varchar(200) NOT NULL CHECK (length(trim(title)) > 0),
        is_done boolean NOT NULL DEFAULT false,
        created_at timestamptz NOT NULL DEFAULT CURRENT_TIMESTAMP
    );
    """))
    await cmd.ExecuteNonQueryAsync();

app.UseDefaultFiles();
app.UseStaticFiles();
app.MapGet("/health", async () => {
    await using var cmd = db.CreateCommand("SELECT 1");
    await cmd.ExecuteScalarAsync();
    return Results.Ok(new { status = "ok", database = "PostgreSQL" });
});
app.MapGet("/api/checks", async () => {
    var tasks = new List<RelayCheck>();
    await using var cmd = db.CreateCommand("SELECT id, title, is_done, created_at FROM relay_checks ORDER BY id DESC");
    await using var reader = await cmd.ExecuteReaderAsync();
    while (await reader.ReadAsync())
        tasks.Add(new(reader.GetInt32(0), reader.GetString(1), reader.GetBoolean(2), reader.GetDateTime(3)));
    return Results.Ok(tasks);
});
app.MapPost("/api/checks", async Task<IResult> (NewCheck request) => {
    var title = request.Title?.Trim();
    if (string.IsNullOrEmpty(title) || title.Length > 200)
        return Results.BadRequest(new { error = "Введите название сценария от 1 до 200 символов." });
    await using var cmd = db.CreateCommand("INSERT INTO relay_checks(title) VALUES ($1) RETURNING id, title, is_done, created_at");
    cmd.Parameters.AddWithValue(title);
    await using var reader = await cmd.ExecuteReaderAsync();
    await reader.ReadAsync();
    var task = new RelayCheck(reader.GetInt32(0), reader.GetString(1), reader.GetBoolean(2), reader.GetDateTime(3));
    return Results.Created($"/api/checks/{task.Id}", task);
});
app.MapPatch("/api/checks/{id:int}", async Task<IResult> (int id, UpdateCheck request) => {
    await using var cmd = db.CreateCommand("UPDATE relay_checks SET is_done = $1 WHERE id = $2");
    cmd.Parameters.AddWithValue(request.IsDone);
    cmd.Parameters.AddWithValue(id);
    return await cmd.ExecuteNonQueryAsync() == 0 ? Results.NotFound() : Results.NoContent();
});
app.MapDelete("/api/checks/{id:int}", async Task<IResult> (int id) => {
    await using var cmd = db.CreateCommand("DELETE FROM relay_checks WHERE id = $1");
    cmd.Parameters.AddWithValue(id);
    return await cmd.ExecuteNonQueryAsync() == 0 ? Results.NotFound() : Results.NoContent();
});
app.Run();
record NewCheck(string? Title);
record UpdateCheck(bool IsDone);
record RelayCheck(int Id, string Title, bool IsDone, DateTime CreatedAt);
