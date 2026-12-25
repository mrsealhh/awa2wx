using System;
using System.Collections.Generic;
using System.Linq;

namespace TodoMini;

/// <summary>
/// Page component written in plain C#. awa2wx compiles this class to JS and generates
/// pages/todo/todo.js automatically: public readable members become view data and public
/// methods become event handlers / __event dispatch targets.
/// </summary>
public class TodoPage
{
    private readonly List<TodoItem> _items = new();
    private int _nextId = 1;

    public string NewTitle { get; set; } = string.Empty;

    // 0 = all, 1 = active, 2 = done
    public int Filter { get; set; } = 0;

    public List<TodoItem> Items => _items;
    public int TotalCount => _items.Count;
    public int ActiveCount => _items.Count(i => !i.Done);
    public int DoneCount => _items.Count(i => i.Done);

    public List<TodoItem> VisibleItems => _items
        .Where(i => Filter == 0 || (Filter == 1 && !i.Done) || (Filter == 2 && i.Done))
        .ToList();

    public string Summary => $"{ActiveCount} 项待办 · {DoneCount} 项已完成";

    public string EmptyText => Filter == 0
        ? "还没有待办，先添加一条吧"
        : Filter == 1 ? "没有未完成的待办" : "还没有已完成的事项";

    public TodoPage()
    {
        _items.Add(new TodoItem(_nextId++, "验证 C# → JS 编译产物"));
        _items.Add(new TodoItem(_nextId++, "把 TodoPage 绑定到 .awaui 页面", true));
        _items.Add(new TodoItem(_nextId++, "在微信开发者工具里点一下"));
    }

    public void OnNewTitleInput(string value)
    {
        NewTitle = value ?? string.Empty;
    }

    public void AddTodo()
    {
        string title = NewTitle.Trim();
        if (string.IsNullOrWhiteSpace(title))
        {
            return;
        }
        _items.Add(new TodoItem(_nextId++, title));
        NewTitle = string.Empty;
    }

    public void ToggleTodo(int id)
    {
        foreach (var item in _items)
        {
            if (item.Id == id)
            {
                item.Done = !item.Done;
                return;
            }
        }
    }

    public void RemoveTodo(int id)
    {
        for (int i = _items.Count - 1; i >= 0; i--)
        {
            if (_items[i].Id == id)
            {
                _items.RemoveAt(i);
            }
        }
    }

    public void SetFilter(int filter)
    {
        Filter = filter;
    }

    public void ClearDone()
    {
        for (int i = _items.Count - 1; i >= 0; i--)
        {
            if (_items[i].Done)
            {
                _items.RemoveAt(i);
            }
        }
    }
}
