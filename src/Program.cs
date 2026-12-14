using Npgsql;

var builder = WebApplication.CreateBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("Tasks")
    ?? throw new InvalidOperationException("ConnectionStrings__Tasks is required.");
builder.Services.AddSingleton(NpgsqlDataSource.Create(connectionString));
var app = builder.Build();
var db = app.Services.GetRequiredService<NpgsqlDataSource>();
await using (var cmd = db.CreateCommand("""
    CREATE TABLE IF NOT EXISTS tasks (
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
app.MapGet("/api/tasks", async () => {
    var tasks = new List<TaskItem>();
    await using var cmd = db.CreateCommand("SELECT id, title, is_done, created_at FROM tasks ORDER BY id DESC");
    await using var reader = await cmd.ExecuteReaderAsync();
    while (await reader.ReadAsync())
        tasks.Add(new(reader.GetInt32(0), reader.GetString(1), reader.GetBoolean(2), reader.GetDateTime(3)));
    return Results.Ok(tasks);
});
app.MapPost("/api/tasks", async Task<IResult> (NewTask request) => {
    var title = request.Title?.Trim();
    if (string.IsNullOrEmpty(title) || title.Length > 200)
        return Results.BadRequest(new { error = "Введите название от 1 до 200 символов." });
    await using var cmd = db.CreateCommand("INSERT INTO tasks(title) VALUES ($1) RETURNING id, title, is_done, created_at");
    cmd.Parameters.AddWithValue(title);
    await using var reader = await cmd.ExecuteReaderAsync();
    await reader.ReadAsync();
    var task = new TaskItem(reader.GetInt32(0), reader.GetString(1), reader.GetBoolean(2), reader.GetDateTime(3));
    return Results.Created($"/api/tasks/{task.Id}", task);
});
app.MapPatch("/api/tasks/{id:int}", async Task<IResult> (int id, UpdateTask request) => {
    await using var cmd = db.CreateCommand("UPDATE tasks SET is_done = $1 WHERE id = $2");
    cmd.Parameters.AddWithValue(request.IsDone);
    cmd.Parameters.AddWithValue(id);
    return await cmd.ExecuteNonQueryAsync() == 0 ? Results.NotFound() : Results.NoContent();
});
app.MapDelete("/api/tasks/{id:int}", async Task<IResult> (int id) => {
    await using var cmd = db.CreateCommand("DELETE FROM tasks WHERE id = $1");
    cmd.Parameters.AddWithValue(id);
    return await cmd.ExecuteNonQueryAsync() == 0 ? Results.NotFound() : Results.NoContent();
});
app.Run();
record NewTask(string? Title);
record UpdateTask(bool IsDone);
record TaskItem(int Id, string Title, bool IsDone, DateTime CreatedAt);
