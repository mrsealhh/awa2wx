namespace TodoMini;

public sealed class TodoItem
{
    public int Id { get; set; }
    public string Title { get; set; }
    public bool Done { get; set; }

    public TodoItem(int id, string title, bool done = false)
    {
        Id = id;
        Title = title;
        Done = done;
    }
}
