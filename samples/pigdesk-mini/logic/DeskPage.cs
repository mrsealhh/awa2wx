using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Awa2Wx;

namespace PigDeskMini;

public sealed class TabView
{
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
    public string Label { get; set; } = "";
    public string ImagePath { get; set; } = "";
    public string Css { get; set; } = "";
}

public sealed class FilterOption
{
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
    public int Index { get; set; }
    public string Label { get; set; } = "";
    public string Css { get; set; } = "";
}

public sealed class DishItemView
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public string ImagePath { get; set; } = "";
    public bool Removable { get; set; }
}

public sealed class ReceiptRow
{
    public string Key { get; set; } = "";
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Subtitle { get; set; } = "";
    public string Result { get; set; } = "";
    public string ResultCss { get; set; } = "";
    public string ImagePath { get; set; } = "";
}

public sealed class SliceView
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public string AmountText { get; set; } = "";
    public string ShareText { get; set; } = "";
    public string WidthStyle { get; set; } = "";
}

public sealed class KeyView
{
    public string Key { get; set; } = "";
    public string Label { get; set; } = "";
    public string Css { get; set; } = "";
}

public sealed class ChartBarView
{
    public string Key { get; set; } = "";
    public int Index { get; set; }
    public string Label { get; set; } = "";
    public string AmountText { get; set; } = "";
    public string HeightStyle { get; set; } = "";
    public string Css { get; set; } = "";
}

public sealed class BadgeView
{
    public string Key { get; set; } = "";
    public string Title { get; set; } = "";
    public string Status { get; set; } = "";
    public string ImagePath { get; set; } = "";
    public string Css { get; set; } = "";
}

public sealed class FocusPresetView
{
    public string Key { get; set; } = "";
    public int Value { get; set; }
    public string Label { get; set; } = "";
    public string Css { get; set; } = "";
}

public sealed class ModeOption
{
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
    public string Label { get; set; } = "";
    public string Css { get; set; } = "";
}

public sealed partial class DeskPage : AwAUI.UI.Component
{
    private const string StorageKey = "pigdesk-mini.v1";

    private Club _club = Club.CreateDefault();
    private readonly MealApproval _meal = new MealApproval();

    private bool _loaded;
    private bool _visible;
    private bool _loopRunning;
    private string _todayKey = "";
    private string _tab = "home";
    private string _sheet = "";
    private readonly List<string> _trail = new List<string>();
    private string _hint = "";
    private string _problem = "";
    private int _hintToken;

    // Selected receipt id.
    private string _entryId = "";

    // Focus timer.
    private bool _focusActive;
    private bool _focusPaused;
    private DateTime _focusDeadline = DateTime.MinValue;
    private int _focusPausedRemaining;
    private int _focusMinutes;
    private string _focusTask = "";

    // Rest timer (摸鱼工资).
    private bool _restActive;
    private bool _restPaused;
    private int _restCarriedSeconds;
    private DateTime _restSince = DateTime.MinValue;
    private decimal _restRate;

    // Focus page inputs.
    private bool _fishMode;
    private string _focusTaskInput = "";
    private string _rateInput = "";

    // Bill form.
    private string _billTitle = "";
    private string _billAmount = "";
    private string _billCategory = "餐饮";
    private string _billDateText = "";
    private string _billEditId = "";
    private string _billMealId = "";
    private bool _filedWasEdit;

    // Menu.
    private bool _arrange;
    private string _newDish = "";

    // Ledger / archive paging.
    private Period _period = Period.Week;
    private DateTime _anchor = DateTime.Today;
    private int _bucket = -1;
    private int _limit = 20;
    private string _archiveFilter = "all";

    // Sleep.
    private bool _nap;
    private string _sleepEditId = "";
    private bool _sleepFromPending;
    private bool _sleepNap;
    private string _sleepStartText = "";
    private string _sleepEndText = "";

    // Annual report.
    private int _year = DateTime.Today.Year;

    // Rename.
    private string _nameInput = "";
    private bool _nameIsPet;

    // Bedtime input (HH:mm).
    private string _bedTimeInput = "";

    // Pet.
    private string _gesture = "idle";
    private int _gestureToken;

    // ------------------------------------------------------------------ lifecycle

    protected override void OnMount()
    {
        base.OnMount();
        _visible = true;
        _ = InitAsync();
    }

    protected void OnShow()
    {
        _visible = true;
        if (_loaded)
        {
            RefreshNow();
            EnsureLoop();
        }
    }

    protected void OnHide()
    {
        _visible = false;
    }

    protected void OnUnload()
    {
        Save();
        _visible = false;
        _loaded = false;
    }

    private async Task InitAsync()
    {
        await RestoreAsync();
        _loaded = true;
        _todayKey = DateTime.Today.ToString("yyyy-MM-dd");
        DateTime now = DateTime.Now;
        if (_club.Pig.LastMeal == DateTime.MinValue) _club.Pig.LastMeal = now;
        _club.Pig.ImportHistory(_club.Entries);
        if (_club.Sleep.Pending == null && !_club.Sleep.HasNextReminder) _club.Sleep.Plan(now);
        RestoreBookmark(now);
        RefreshNow();
        EnsureLoop();
    }

    // ------------------------------------------------------------------ timer loop

    private void EnsureLoop()
    {
        if (_loopRunning || !_loaded) return;
        _loopRunning = true;
        _ = LoopAsync();
    }

    private async Task LoopAsync()
    {
        try
        {
            while (_visible && _loaded)
            {
                await Task.Delay(1000);
                if (!_visible || !_loaded) break;
                RefreshNow();
            }
        }
        finally
        {
            _loopRunning = false;
            if (_visible && _loaded) EnsureLoop();
        }
    }

    // Public so verification harnesses can advance a mocked clock deterministically.
    public void RefreshNow()
    {
        DateTime now = DateTime.Now;
        if (CheckFocusComplete(now)) { }
        int alert = _club.Sleep.Poll(now);
        if (alert != 0)
        {
            if (alert == 2)
            {
                Hint(_club.Sleep.Notify ? "午休时间到，醒来后请确认。" : "午休计时结束，稍后请确认起床时间。");
                _ = Wx.NotifyForeground("午休时间到", "醒来后请确认起床时间。");
            }
            else if (alert == 1)
            {
                Hint("到点啦，记得早点休息。");
                _ = Wx.NotifyForeground("就寝提醒", "到点啦，记得早点休息。");
            }
            Save();
        }
        string key = DateTime.Today.ToString("yyyy-MM-dd");
        if (key != _todayKey) _todayKey = key;
        Invalidate();
    }

    private bool CheckFocusComplete(DateTime now)
    {
        if (!_focusActive || _focusPaused) return false;
        if (now < _focusDeadline) return false;
        string title = _focusTask != "" ? _focusTask : "日常专注";
        Item item = new Item
        {
            Id = Guid.NewGuid(),
            Type = Kind.Focus,
            Title = title,
            When = _focusDeadline,
            Minutes = _focusMinutes,
        };
        _focusActive = false;
        _focusPaused = false;
        _focusTask = "";
        _focusMinutes = 0;
        _focusDeadline = DateTime.MinValue;
        _focusPausedRemaining = 0;
        AddEntryInternal(item, "complete", item.When);
        if (_tab == "focus" && _sheet == "")
        {
            _entryId = item.Id.ToString();
            ShowSheet("receipt", false);
        }
        else
        {
            Hint("专注已完成，回执已归档。");
        }
        return true;
    }

    // ------------------------------------------------------------------ focus / rest

    private int FocusRemaining(DateTime now)
    {
        if (!_focusActive) return _club.Minutes * 60;
        if (_focusPaused) return _focusPausedRemaining;
        double seconds = (_focusDeadline - now).TotalSeconds;
        if (seconds <= 0) return 0;
        return (int)Math.Ceiling(seconds);
    }

    private long RestSeconds(DateTime now)
    {
        if (!_restActive) return 0;
        if (_restPaused) return _restCarriedSeconds;
        double delta = (now - _restSince).TotalSeconds;
        if (delta < 0) delta = 0;
        return _restCarriedSeconds + (long)delta;
    }

    private decimal RestEstimate(DateTime now)
    {
        if (!_restActive || _restRate <= 0m) return 0m;
        return Math.Round(_restRate * RestSeconds(now) / 3600m, 2, MidpointRounding.AwayFromZero);
    }

    private static string Clock(long seconds)
    {
        if (seconds < 0) seconds = 0;
        long h = seconds / 3600;
        long m = (seconds / 60) % 60;
        long s = seconds % 60;
        if (h > 0) return Two(h) + ":" + Two(m) + ":" + Two(s);
        return Two(m) + ":" + Two(s);
    }

    private static string Two(long value) => value < 10 ? "0" + value : value.ToString();

    private bool ActiveTimer => _focusActive || _restActive;
    private bool Sleeping => _club.Sleep.Pending != null;

    public bool TimerActive => ActiveTimer;
    public bool TimerPaused => _restActive ? _restPaused : _focusPaused;
    public string ClockText => _restActive ? Clock(RestSeconds(DateTime.Now)) : (_focusActive ? Clock(FocusRemaining(DateTime.Now)) : Clock(_fishMode ? 0 : _club.Minutes * 60));
    public string PayEstimateText
    {
        get
        {
            if (!_restActive || _club.HourlyRate <= 0m) return "";
            return "预计 ¥ " + RestEstimate(DateTime.Now).ToString("0.00");
        }
    }
    public bool HasPayNote => PayEstimateText.Length > 0;
    public string TodayTimerTitle => _fishMode ? "今日摸鱼" : "今日专注";
    public bool HasTodayTimerRows => TodayTimerRows.Count > 0;

    public string TimerCaption
    {
        get
        {
            if (!ActiveTimer) return _fishMode ? "摸鱼计时" : "专注计时";
            if (TimerPaused) return "已暂停";
            if (_restActive) return "摸鱼中";
            return _focusTask.Trim().Length > 0 ? _focusTask : "专注中";
        }
    }

    public string TimerPauseLabel => TimerPaused ? "继续" : "暂停";
    public string TimerSettleLabel => _restActive ? "结算摸鱼" : "结束专注";
    public string StartButtonLabel => Sleeping ? "前往确认起床" : (_fishMode ? "开始摸鱼" : "开始专注");
    public bool ShowFocusTaskInput => !_fishMode;
    public bool ShowRateInput => _fishMode;
    public List<ModeOption> FocusModes
    {
        get
        {
            var list = new List<ModeOption>();
            list.Add(new ModeOption { Key = "focus", Value = "focus", Label = "专注", Css = !_fishMode ? "option chosen" : "option" });
            list.Add(new ModeOption { Key = "rest", Value = "rest", Label = "摸鱼", Css = _fishMode ? "option chosen" : "option" });
            return list;
        }
    }

    public List<FocusPresetView> FocusPresets
    {
        get
        {
            var list = new List<FocusPresetView>();
            int[] lengths = new int[] { 15, 25, 45 };
            for (int i = 0; i < lengths.Length; i++)
            {
                int value = lengths[i];
                list.Add(new FocusPresetView { Key = value.ToString(), Value = value, Label = value + " 分钟", Css = _club.Minutes == value ? "option chosen" : "option" });
            }
            return list;
        }
    }

    public string FocusTaskValue => _focusTaskInput;
    public string RateValue => _rateInput;

    public string TimerSummaryText
    {
        get
        {
            Kind kind = _fishMode ? Kind.Rest : Kind.Focus;
            DateTime today = DateTime.Today;
            int count = 0;
            long seconds = 0;
            int minutes = 0;
            for (int i = 0; i < _club.Entries.Count; i++)
            {
                Item e = _club.Entries[i];
                if (e.Type == kind && e.When.Date == today)
                {
                    count++;
                    if (kind == Kind.Rest) seconds += e.Seconds;
                    else minutes += e.Minutes;
                }
            }
            string total = kind == Kind.Rest ? Clock(seconds) : SleepSlip.Span(minutes);
            return count + " 次　累计 " + total;
        }
    }

    public List<ReceiptRow> TodayTimerRows => TodayTimerRowsInternal(_limit);

    private List<ReceiptRow> TodayTimerRowsInternal(int limit)
    {
        var rows = new List<ReceiptRow>();
        Kind kind = _fishMode ? Kind.Rest : Kind.Focus;
        DateTime today = DateTime.Today;
        int count = 0;
        for (int i = 0; i < _club.Entries.Count && count < limit; i++)
        {
            Item e = _club.Entries[i];
            if (e.Type != kind || e.When.Date != today) continue;
            rows.Add(MakeRow(e, true));
            count++;
        }
        return rows;
    }

    public void SetMode(string mode)
    {
        bool wantRest = mode == "rest";
        if (ActiveTimer && wantRest != _fishMode)
        {
            Hint("请先结束当前计时。");
            return;
        }
        _fishMode = wantRest;
        _problem = "";
    }

    public void SetPreset(int minutes)
    {
        if (minutes is < 1 or > 120) return;
        _club.Minutes = minutes;
        Save();
        _problem = "";
    }

    public void OnTaskInput(string value) => _focusTaskInput = value == null ? "" : value;
    public void OnRateInput(string value) => _rateInput = value == null ? "" : value;

    public void StartTimer()
    {
        if (Sleeping)
        {
            ShowSheet("sleep", false);
            return;
        }
        if (ActiveTimer) return;
        _problem = "";
        _hint = "";
        _hintToken++;
        DateTime now = DateTime.Now;
        if (_fishMode)
        {
            decimal? rate = MoneyInput.ReadRate(_rateInput);
            if (!rate.HasValue)
            {
                Explain("时薪须为 0.01 至 999999 元，最多两位小数，留空只计时。");
                return;
            }
            _club.HourlyRate = rate.Value;
            _restActive = true;
            _restPaused = false;
            _restCarriedSeconds = 0;
            _restSince = now;
            _restRate = rate.Value;
        }
        else
        {
            string task = _focusTaskInput == null ? "" : _focusTaskInput.Trim();
            if (task.Length > 24)
            {
                Explain("专注事项最多 24 个字。");
                return;
            }
            if (_club.Minutes < 1 || _club.Minutes > 120)
            {
                Explain("专注时长需在 1 至 120 分钟之间。");
                return;
            }
            _focusActive = true;
            _focusTask = task;
            _focusMinutes = _club.Minutes;
            _focusPaused = false;
            _focusPausedRemaining = 0;
            _focusDeadline = now.AddMinutes(_club.Minutes);
        }
        Save();
        SetGesture(_fishMode ? "rest" : "work");
    }

    public void PauseTimer()
    {
        DateTime now = DateTime.Now;
        if (_restActive)
        {
            if (_restPaused)
            {
                _restSince = now;
                _restPaused = false;
            }
            else
            {
                _restCarriedSeconds = (int)RestSeconds(now);
                _restPaused = true;
            }
            Save();
            SetGesture(_restPaused ? "idle" : "rest");
            return;
        }
        if (!_focusActive) return;
        if (_focusPaused)
        {
            _focusDeadline = now.AddSeconds(_focusPausedRemaining);
            _focusPaused = false;
            Save();
            SetGesture("work");
            return;
        }
        int remaining = FocusRemaining(now);
        if (remaining <= 0)
        {
            CheckFocusComplete(now);
            Save();
            return;
        }
        _focusPausedRemaining = remaining;
        _focusPaused = true;
        _focusDeadline = DateTime.MinValue;
        Save();
        SetGesture("idle");
    }

    public void SettleRest()
    {
        if (!_restActive) return;
        DateTime now = DateTime.Now;
        long seconds = RestSeconds(now);
        if (seconds < 1)
        {
            Hint("请至少计时 1 秒后再结算。");
            return;
        }
        decimal pay = RestEstimate(now);
        Item item = new Item
        {
            Id = Guid.NewGuid(),
            Type = Kind.Rest,
            Title = "摸鱼小憩",
            When = now,
            Seconds = seconds,
            EstimatedPay = pay,
        };
        _restActive = false;
        _restPaused = false;
        _restCarriedSeconds = 0;
        _club.ActiveTimer = null;
        AddEntryInternal(item, "complete", now);
        _entryId = item.Id.ToString();
        Save();
        ShowSheet("receipt", false);
    }

    public void PromptAbort()
    {
        if (_restActive)
        {
            SettleRest();
            return;
        }
        if (!_focusActive) return;
        ShowSheet("abort", true);
    }

    public void ConfirmAbort()
    {
        _focusActive = false;
        _focusPaused = false;
        _focusTask = "";
        _focusMinutes = 0;
        _focusDeadline = DateTime.MinValue;
        _focusPausedRemaining = 0;
        _club.ActiveTimer = null;
        Save();
        ShowSheet("", false);
        SetGesture("idle");
        Hint("已放弃本轮专注。");
    }

    public void QuickFocus()
    {
        if (Sleeping)
        {
            ShowSheet("sleep", false);
            return;
        }
        if (ActiveTimer)
        {
            GoTab("focus");
            return;
        }
        _fishMode = false;
        GoTab("focus");
        StartTimer();
    }

    public void OpenFocusTab()
    {
        GoTab("focus");
    }

    public void OpenFocusArchive()
    {
        _archiveFilter = _fishMode ? "rest" : "focus";
        _limit = 20;
        ShowSheet("archive", false);
    }

    // ------------------------------------------------------------------ persistence

    private static string Esc(string value)
    {
        if (value == null) return "";
        return value.Replace("\\", "\\\\").Replace("|", "\\p").Replace("\n", "\\n").Replace("\r", "\\r");
    }

    private static string Unesc(string value)
    {
        if (value == null) return "";
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            if (c == '\\' && i + 1 < value.Length)
            {
                char n = value[i + 1];
                if (n == 'p') { sb.Append('|'); i++; continue; }
                if (n == 'n') { sb.Append('\n'); i++; continue; }
                if (n == 'r') { sb.Append('\r'); i++; continue; }
                if (n == '\\') { sb.Append('\\'); i++; continue; }
            }
            sb.Append(c);
        }
        return sb.ToString();
    }

    private static string Flag(bool value) => value ? "1" : "0";
    private static bool Bit(string value) => value == "1";

    private static string DateText(DateTime value) => value.ToString("yyyy-MM-dd HH:mm:ss");
    private static DateTime ParseDateText(string value) => DateTime.Parse(value);

    private string Serialize()
    {
        var sb = new System.Text.StringBuilder();
        sb.Append("PIGDESK1\n");
        sb.Append("CLUB|").Append(Esc(_club.Name)).Append('|').Append(Esc(_club.Number)).Append('|')
          .Append(_club.Joined.ToString("yyyy-MM-dd")).Append('|')
          .Append(_club.HourlyRate.ToString("0.##")).Append('|').Append(_club.Minutes).Append('|')
          .Append(Flag(_club.AvoidRepeats)).Append('|').Append(Flag(_club.HideHallAmounts)).Append('|')
          .Append(Flag(_club.NotifyFocus)).Append('|').Append(Flag(_club.ReduceMotion)).Append('|')
          .Append(Flag(_club.DarkMode)).Append('\n');
        SleepSchedule sl = _club.Sleep;
        sb.Append("SLEEP|").Append(Flag(sl.Remind)).Append('|').Append(Flag(sl.Notify)).Append('|')
          .Append(sl.ReminderMinutes).Append('|').Append(sl.NapMinutes).Append('|')
          .Append(Flag(sl.HasNextReminder)).Append('|')
          .Append(sl.HasNextReminder ? DateText(sl.NextReminder) : "").Append('|')
          .Append(sl.Pending != null ? "1" : "0").Append('|')
          .Append(sl.Pending != null ? DateText(sl.Pending.Started) : "").Append('|')
          .Append(sl.Pending != null && sl.Pending.Nap ? "1" : "0").Append('|')
          .Append(sl.Pending != null ? sl.Pending.Minutes : 0).Append('|')
          .Append(sl.Pending != null && sl.Pending.Notified ? "1" : "0").Append('\n');
        PigProfile pig = _club.Pig;
        sb.Append("PIG|").Append(Esc(pig.Name)).Append('|').Append(Flag(pig.Imported)).Append('|')
          .Append(pig.FeedCount).Append('|').Append(pig.FoodAfterMeal).Append('|')
          .Append(DateText(pig.LastMeal)).Append('|').Append(Flag(pig.ReactionTips)).Append('|')
          .Append(Esc(string.Join(",", pig.Stamps))).Append('\n');
        for (int i = 0; i < _club.Menu.Count; i++)
        {
            sb.Append("M|").Append(Esc(_club.Menu[i])).Append('\n');
        }
        for (int i = 0; i < _club.Entries.Count; i++)
        {
            Item e = _club.Entries[i];
            sb.Append("E|").Append(e.Id.ToString()).Append('|').Append((int)e.Type).Append('|')
              .Append(Esc(e.Title)).Append('|').Append(DateText(e.When)).Append('|')
              .Append(e.Cost.ToString("0.##")).Append('|').Append(e.Minutes).Append('|')
              .Append(Esc(e.Category)).Append('|').Append(e.Seconds).Append('|')
              .Append(e.EstimatedPay.ToString("0.##")).Append('|').Append(Flag(e.IsNap)).Append('|')
              .Append(Esc(e.MealId)).Append('\n');
        }
        TimerState mark = BuildBookmark(DateTime.Now);
        if (mark != null)
        {
            sb.Append("T|").Append(Flag(mark.Rest)).Append('|').Append(Esc(mark.Task)).Append('|')
              .Append(Flag(mark.Paused)).Append('|').Append(mark.SpentSeconds).Append('|')
              .Append(mark.Minutes).Append('|').Append(mark.Rate.ToString("0.##")).Append('|')
              .Append(DateText(mark.SavedAt)).Append('\n');
        }
        return sb.ToString();
    }

    private TimerState? BuildBookmark(DateTime now)
    {
        if (!ActiveTimer) return null;
        TimerState mark = new TimerState();
        mark.Rest = _restActive;
        mark.Task = _focusTask;
        mark.Paused = _restActive ? _restPaused : _focusPaused;
        mark.SpentSeconds = _restActive ? (int)RestSeconds(now) : _focusMinutes * 60 - FocusRemaining(now);
        mark.Minutes = _focusMinutes;
        mark.Rate = _restActive ? _restRate : 0m;
        mark.SavedAt = now;
        return mark;
    }

    private void Save()
    {
        if (!_loaded) return;
        _club.ActiveTimer = BuildBookmark(DateTime.Now);
        _ = Wx.SetStorage(StorageKey, Serialize());
    }

    private static Club ParseClub(string text)
    {
        Club club = new Club();
        club.Menu = new List<string>();
        club.Entries = new List<Item>();
        club.Pig = new PigProfile();
        club.Sleep = new SleepSchedule();
        string[] lines = text.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim();
            if (line.Length == 0 || line == "PIGDESK1") continue;
            string[] p = line.Split('|');
            if (p.Length == 0) continue;
            string tag = p[0];
            if (tag == "CLUB" && p.Length >= 11)
            {
                club.Name = Unesc(p[1]);
                club.Number = Unesc(p[2]);
                club.Joined = DateTime.Parse(p[3]);
                club.HourlyRate = decimal.Parse(p[4]);
                club.Minutes = int.Parse(p[5]);
                club.AvoidRepeats = Bit(p[6]);
                club.HideHallAmounts = Bit(p[7]);
                club.NotifyFocus = Bit(p[8]);
                club.ReduceMotion = Bit(p[9]);
                club.DarkMode = Bit(p[10]);
            }
            else if (tag == "SLEEP" && p.Length >= 12)
            {
                SleepSchedule sl = club.Sleep;
                sl.Remind = Bit(p[1]);
                sl.Notify = Bit(p[2]);
                sl.ReminderMinutes = int.Parse(p[3]);
                sl.NapMinutes = int.Parse(p[4]);
                sl.HasNextReminder = Bit(p[5]);
                if (p[6].Length > 0) sl.NextReminder = ParseDateText(p[6]);
                if (Bit(p[7]))
                {
                    SleepRequest req = new SleepRequest();
                    if (p[8].Length > 0) req.Started = ParseDateText(p[8]);
                    req.Nap = Bit(p[9]);
                    req.Minutes = int.Parse(p[10]);
                    req.Notified = Bit(p[11]);
                    sl.Pending = req;
                }
            }
            else if (tag == "PIG" && p.Length >= 8)
            {
                PigProfile pig = club.Pig;
                pig.Name = Unesc(p[1]);
                pig.Imported = Bit(p[2]);
                pig.FeedCount = int.Parse(p[3]);
                pig.FoodAfterMeal = int.Parse(p[4]);
                pig.LastMeal = ParseDateText(p[5]);
                pig.ReactionTips = Bit(p[6]);
                string stamps = Unesc(p[7]);
                if (stamps.Length > 0)
                {
                    string[] parts = stamps.Split(',');
                    for (int s = 0; s < parts.Length; s++)
                    {
                        if (parts[s].Length > 0) pig.Stamps.Add(parts[s]);
                    }
                }
            }
            else if (tag == "M" && p.Length >= 2)
            {
                club.Menu.Add(Unesc(p[1]));
            }
            else if (tag == "E" && p.Length >= 12)
            {
                Item e = new Item();
                e.Id = Guid.Parse(p[1]);
                e.Type = (Kind)int.Parse(p[2]);
                e.Title = Unesc(p[3]);
                e.When = ParseDateText(p[4]);
                e.Cost = decimal.Parse(p[5]);
                e.Minutes = int.Parse(p[6]);
                e.Category = Unesc(p[7]);
                e.Seconds = long.Parse(p[8]);
                e.EstimatedPay = decimal.Parse(p[9]);
                e.IsNap = Bit(p[10]);
                e.MealId = Unesc(p[11]);
                club.Entries.Add(e);
            }
            else if (tag == "T" && p.Length >= 8)
            {
                TimerState mark = new TimerState();
                mark.Rest = Bit(p[1]);
                mark.Task = Unesc(p[2]);
                mark.Paused = Bit(p[3]);
                mark.SpentSeconds = int.Parse(p[4]);
                mark.Minutes = int.Parse(p[5]);
                mark.Rate = decimal.Parse(p[6]);
                mark.SavedAt = ParseDateText(p[7]);
                club.ActiveTimer = mark;
            }
        }
        if (club.Menu.Count == 0) club.Menu.Add("黄焖鸡米饭");
        if (club.Number == null || club.Number.Length == 0) club.Number = "FZ-" + DateTime.Now.Millisecond.ToString();
        return club;
    }

    private async Task RestoreAsync()
    {
        string saved = "";
        try
        {
            saved = await Wx.GetStorage(StorageKey);
        }
        catch (Exception)
        {
            saved = "";
        }
        if (saved == null || saved.Length == 0)
        {
            _club = Club.CreateDefault();
            return;
        }
        try
        {
            _club = ParseClub(saved);
            _problem = "";
        }
        catch (Exception)
        {
            _club = Club.CreateDefault();
            _problem = "存档读取失败，已启用新的本机账本。";
        }
    }

    private void RestoreBookmark(DateTime now)
    {
        TimerState? mark = _club.ActiveTimer;
        if (mark == null) return;
        if (Sleeping)
        {
            _club.ActiveTimer = null;
            return;
        }
        int extra = 0;
        if (!mark.Paused && now > mark.SavedAt)
        {
            double delta = (now - mark.SavedAt).TotalSeconds;
            if (delta > 0) extra = (int)delta;
        }
        if (mark.Rest)
        {
            if (mark.Rate < 0m || mark.Rate > MoneyInput.Max)
            {
                _club.ActiveTimer = null;
                return;
            }
            int seconds = mark.SpentSeconds + extra;
            if (seconds < 0) seconds = 0;
            _restActive = true;
            _restRate = mark.Rate;
            _restCarriedSeconds = seconds;
            _restPaused = mark.Paused;
            _restSince = now;
            _fishMode = true;
        }
        else
        {
            int total = mark.Minutes * 60;
            if (mark.Minutes < 1 || mark.Minutes > 120)
            {
                _club.ActiveTimer = null;
                return;
            }
            int spent = mark.SpentSeconds + extra;
            int remaining = total - spent;
            if (remaining < 0) remaining = 0;
            _focusActive = true;
            _focusTask = mark.Task == null ? "" : mark.Task;
            _focusMinutes = mark.Minutes;
            _focusPaused = mark.Paused;
            if (mark.Paused)
            {
                _focusPausedRemaining = remaining;
                _focusDeadline = DateTime.MinValue;
            }
            else
            {
                _focusPausedRemaining = 0;
                _focusDeadline = now.AddSeconds(remaining);
            }
            _fishMode = false;
        }
    }

    // ------------------------------------------------------------------ feedback / sheets

    private void ResetFeedback()
    {
        _problem = "";
        _hint = "";
        _hintToken++;
    }

    private void Hint(string text)
    {
        _problem = "";
        _hint = text;
        _hintToken++;
        int token = _hintToken;
        _ = ClearHintAsync(token);
    }

    private async Task ClearHintAsync(int token)
    {
        await Task.Delay(3000);
        if (token == _hintToken && _hint.Length > 0)
        {
            _hint = "";
            Invalidate();
        }
    }

    private void Explain(string text)
    {
        _hint = "";
        _hintToken++;
        _problem = text;
    }

    public void DismissNotice()
    {
        ResetFeedback();
    }

    private void ShowSheet(string view, bool nested)
    {
        ResetFeedback();
        if (nested && _sheet != "")
        {
            _trail.Add(_sheet);
        }
        else if (!nested)
        {
            _trail.Clear();
        }
        _sheet = view;
    }

    public void BackSheet()
    {
        if (_trail.Count > 0)
        {
            _sheet = _trail[_trail.Count - 1];
            _trail.RemoveAt(_trail.Count - 1);
        }
        else
        {
            _sheet = "";
        }
        _problem = "";
        _hint = "";
        _hintToken++;
    }

    public void CloseSheet()
    {
        ShowSheet("", false);
    }

    public void DismissSheetBackdrop()
    {
        // Tapping the scrim pops one level (same as the back arrow / mobile Back()).
        BackSheet();
    }

    public bool HasSheet => _sheet != "";
    public string SheetKind => _sheet;
    public bool SheetHasBack => _trail.Count > 0;
    public string NoticeText => _hint.Length > 0 ? _hint : (_sheet == "" ? _problem : "");
    public bool HasNotice => NoticeText.Length > 0;
    public string SheetError => _sheet != "" ? _problem : "";
    public bool HasSheetError => SheetError.Length > 0;

    public string SheetTitle
    {
        get
        {
            if (_sheet == "menu") return "我的菜单";
            if (_sheet == "decision") return "干饭批文";
            if (_sheet == "bill") return _billEditId != "" ? "更正支出" : "记一笔";
            if (_sheet == "filed") return _filedWasEdit ? "更正入账" : "记账回执";
            if (_sheet == "receipt")
            {
                Item? entry = CurrentEntry();
                if (entry != null && entry.Type == Kind.Meal) return "用餐批文";
                return "签章回执";
            }
            if (_sheet == "pass") return "证件办理处";
            if (_sheet == "rename" || _sheet == "petname") return _nameIsPet ? "给猪猪改名" : "修改会员昵称";
            if (_sheet == "sleep") return "睡务管理处";
            if (_sheet == "wake")
            {
                if (_sleepEditId != "") return "更正睡务";
                if (Sleeping || _sleepFromPending) return "确认起床";
                return _sleepNap ? "补记午休" : "补记睡眠";
            }
            if (_sheet == "annual") return "年度趣味报告";
            if (_sheet == "archive") return "综合档案室";
            if (_sheet == "delete") return "删除回执";
            if (_sheet == "abort") return "结束当前专注";
            if (_sheet == "withdraw") return "撤销睡眠登记";
            if (_sheet == "bedtime") return "就寝提醒时间";
            return "";
        }
    }

    // ------------------------------------------------------------------ header / tabs

    private static readonly string[] TabKeys = new string[] { "home", "focus", "ledger", "pet", "mine" };
    private static readonly string[] TabTitles = new string[] { "猪事办", "时间管理处", "财政管理处", "猪猪养成处", "我的" };
    private static readonly string[] TabLabels = new string[] { "大厅", "专注", "账本", "养成", "我的" };
    private static readonly string[] TabIcons = new string[] { "hall", "timer", "ledger", "pig", "id" };

    private static int TabIndex(string tab)
    {
        for (int i = 0; i < TabKeys.Length; i++) if (TabKeys[i] == tab) return i;
        return 0;
    }

    private static string WeekdayZh(DateTime day)
    {
        string names = "日一二三四五六";
        return "星期" + names.Substring((int)day.DayOfWeek, 1);
    }

    public string HeaderTitle => TabTitles[TabIndex(_tab)];
    public string HeaderDate => DateTime.Now.ToString("M月d日") + "　" + WeekdayZh(DateTime.Now);
    public bool IsHomeTab => _tab == "home";
    public bool IsFocusTab => _tab == "focus";
    public bool IsLedgerTab => _tab == "ledger";
    public bool IsPetTab => _tab == "pet";
    public bool IsMineTab => _tab == "mine";
    public string PhoneClass => "phone" + (_club.DarkMode ? " dark" : "") + (_club.ReduceMotion ? " reduced" : "");

    public List<TabView> Tabs
    {
        get
        {
            var list = new List<TabView>();
            for (int i = 0; i < TabKeys.Length; i++)
            {
                list.Add(new TabView
                {
                    Key = TabKeys[i],
                    Value = TabKeys[i],
                    Label = TabLabels[i],
                    ImagePath = "/assets/Departments/" + TabIcons[i] + ".svg",
                    Css = _tab == TabKeys[i] ? "tab active" : "tab",
                });
            }
            return list;
        }
    }

    public void SwitchTab(string tab) => GoTab(tab);

    public void GoTab(string tab)
    {
        if (tab == "ledger")
        {
            _bucket = -1;
            _limit = 20;
        }
        if (tab == "focus" && ActiveTimer) _fishMode = _restActive;
        _tab = tab;
        _sheet = "";
        _trail.Clear();
        _problem = "";
        _hint = "";
        _hintToken++;
    }

    public void OpenMine()
    {
        GoTab("mine");
    }

    public void OpenMenu()
    {
        _arrange = false;
        _newDish = "";
        ShowSheet("menu", false);
    }

    public void OpenBill()
    {
        OpenNewBill();
    }

    public bool IsHomeTabActive => _tab == "home";
    public string HomeSleepLabel => Sleeping ? "我醒了" : "睡务登记";
    public string HomeMaskButtonText => _club.HideHallAmounts ? "显示金额" : "隐藏金额";

    public void OpenLedgerTab()
    {
        GoTab("ledger");
    }

    public void OpenPetTab()
    {
        GoTab("pet");
    }

    // ------------------------------------------------------------------ home

    private bool PendingMeal => _meal.Dish != "" && !_meal.Filed;

    private string ClerkNote()
    {
        if (PendingMeal) return _meal.Dish + "已获批，等你确认。";
        string previous = "";
        for (int i = 0; i < _club.Entries.Count; i++)
        {
            if (_club.Entries[i].Type == Kind.Meal)
            {
                previous = _club.Entries[i].Title;
                break;
            }
        }
        if (previous == "") return "菜单上有 " + _club.Menu.Count + " 道菜，猪主任替你挑。";
        if (_club.AvoidRepeats && _club.Menu.Count > 1) return "上回批了" + previous + "，这次换一道？";
        return "上回批了" + previous + "。";
    }

    public string HomeTagline => PendingMeal ? _meal.Dish + "已获批，等你确认。" : "交给猪主任来选。";
    public string HomeClerkNote => ClerkNote();
    public string HomeApplyLabel => PendingMeal ? "查看批复" : "申请选餐";
    public string QuickFocusTitle => _restActive ? "摸鱼计时" : "专注计时";
    public string QuickFocusHint => ActiveTimer ? (TimerPaused ? "已暂停" : "计时中") : "今日 " + _club.TodayMinutes + " 分钟";
    public string QuickFocusLabel => Sleeping ? "确认起床" : (ActiveTimer ? "查看计时" : "开始专注");
    public string TodayCostText => _club.HideHallAmounts ? "¥ ••••" : "¥ " + _club.TodayCost.ToString("0.00");
    public string TodayCostCss => TodayCostText.Length > 9 ? "figure compressed" : "figure";
    public string HideAmountsLabel => _club.HideHallAmounts ? "显示金额" : "隐藏金额";
    public string HideAmountsIcon => _club.HideHallAmounts ? "/assets/pet-sun.svg" : "/assets/pet-ledger.svg";
    public List<ReceiptRow> RecentRows
    {
        get
        {
            var rows = new List<ReceiptRow>();
            int count = _club.Entries.Count < 3 ? _club.Entries.Count : 3;
            for (int i = 0; i < count; i++) rows.Add(MakeRow(_club.Entries[i], true));
            return rows;
        }
    }
    public bool HasEntries => _club.Entries.Count > 0;

    public void HomeApply()
    {
        if (PendingMeal) ShowSheet("decision", false);
        else DrawMeal();
    }

    public void DrawMeal()
    {
        if (PendingMeal)
        {
            ShowSheet("decision", false);
            return;
        }
        _meal.Draw(_club, false, DateTime.Now);
        Save();
        SetGesture("meal");
        ShowSheet("decision", false);
    }

    public void ToggleHideAmounts()
    {
        _club.HideHallAmounts = !_club.HideHallAmounts;
        Save();
    }

    // ------------------------------------------------------------------ meal decision

    public string DecisionDish => _meal.Dish;
    public string DecisionDishImage => PigArt.Dish(_meal.Dish);
    public string DecisionFine => "批文字号：〔" + _meal.Issued.ToString("yyyy") + "〕" + _meal.Issued.ToString("MMddHHmm") + " 号 · 签发人：猪主任";
    public string DecisionSalute => _club.Name + "同志：经研究，批准本餐食用。";
    public string DecisionFoot => _meal.Reviews > 0 ? "已复议 " + _meal.Reviews + " 次，以本次批复为准。" : "本批复当日有效，逾期自动失效。";
    public bool DecisionCanReview => _club.Menu.Count > 1;
    public string DecisionApproveLabel => "就吃这个";

    public void ReviewMeal()
    {
        if (_club.Menu.Count <= 1) return;
        _meal.Draw(_club, true, DateTime.Now);
        _problem = "";
        Save();
        SetGesture("meal");
    }

    public void AcceptMealOnly() => AcceptMeal(false);
    public void AcceptMealAndBill() => AcceptMeal(true);

    private void AcceptMeal(bool withBill)
    {
        DateTime now = DateTime.Now;
        Item? item = _meal.File(now);
        if (item == null)
        {
            Hint("当前没有待确认的批文。");
            return;
        }
        AddEntryInternal(item, "meal", now);
        _entryId = item.Id.ToString();
        if (withBill)
        {
            PrepareBillFromMeal(item);
        }
        else
        {
            Save();
            ShowSheet("", false);
            Hint("批文已归档，准予开饭。");
        }
    }

    // ------------------------------------------------------------------ menu

    public List<DishItemView> DishItems
    {
        get
        {
            var list = new List<DishItemView>();
            for (int i = 0; i < _club.Menu.Count; i++)
            {
                string name = _club.Menu[i];
                list.Add(new DishItemView
                {
                    Key = name,
                    Name = name,
                    ImagePath = PigArt.Dish(name),
                    Removable = _arrange && _club.Menu.Count > 1,
                });
            }
            return list;
        }
    }

    public string MenuCountText => "共 " + _club.Menu.Count + " 道";
    public string ArrangeLabel => _arrange ? "完成" : "整理菜单";
    public string NewDishValue => _newDish;
    public string MenuDrawLabel => PendingMeal ? "查看批复" : "申请选餐";

    public void OnNewDishInput(string value) => _newDish = value == null ? "" : value;

    public void AddDish()
    {
        string? issue = _meal.AddDish(_club, _newDish);
        if (issue != null)
        {
            Explain(issue);
            return;
        }
        _newDish = "";
        Save();
        Hint("已添加到我的菜单。");
    }

    public void RemoveDish(string name)
    {
        string? issue = _meal.RemoveDish(_club, name);
        if (issue != null)
        {
            Explain(issue);
            return;
        }
        Save();
        Hint("已移除" + name);
    }

    public void ToggleArrange()
    {
        _arrange = !_arrange;
        _problem = "";
    }

    public void MenuDraw()
    {
        if (PendingMeal) ShowSheet("decision", false);
        else DrawMeal();
    }

    // ------------------------------------------------------------------ bill form

    private void OpenNewBill()
    {
        DateTime now = DateTime.Now;
        _billTitle = "";
        _billAmount = "";
        _billCategory = "餐饮";
        _billDateText = now.ToString("yyyy-MM-dd");
        _billEditId = "";
        _billMealId = "";
        ShowSheet("bill", true);
    }

    public void BillNewFromLedger()
    {
        _billTitle = "";
        _billAmount = "";
        _billCategory = "餐饮";
        _billDateText = DateTime.Now.ToString("yyyy-MM-dd");
        _billEditId = "";
        _billMealId = "";
        ShowSheet("bill", false);
    }

    private void PrepareBillFromMeal(Item meal)
    {
        _billTitle = meal.Title;
        _billAmount = "";
        _billCategory = "餐饮";
        _billDateText = DateTime.Now.ToString("yyyy-MM-dd");
        _billEditId = "";
        _billMealId = meal.Id.ToString();
        ShowSheet("bill", false);
    }

    public bool IsEditingBill => _billEditId != "";
    public string BillTitleValue => _billTitle;
    public string BillDateValue => _billDateText;
    public string BillAmountDisplay => _billAmount.Length == 0 ? "0.00" : _billAmount;
    public string BillAmountCss => _billAmount.Length == 0 ? "amount stretch muted" : "amount stretch";
    public bool HasBillAmount => _billAmount.Length > 0;
    public string BillSubmitLabel => IsEditingBill ? "保存更正" : "确认入账";
    public string BillTitlePlaceholder => "用途（选填）";

    public List<FilterOption> BillCategoryOptions
    {
        get
        {
            var list = new List<FilterOption>();
            for (int i = 0; i < SpendingCategories.All.Length; i++)
            {
                string name = SpendingCategories.All[i];
                list.Add(new FilterOption
                {
                    Key = name,
                    Value = name,
                    Label = name,
                    Css = name == _billCategory ? "option chosen" : "option",
                });
            }
            return list;
        }
    }

    public List<KeyView> KeypadKeys
    {
        get
        {
            var list = new List<KeyView>();
            string[] keys = new string[] { "1", "2", "3", "4", "5", "6", "7", "8", "9", ".", "0", "del" };
            for (int i = 0; i < keys.Length; i++)
            {
                string key = keys[i];
                list.Add(new KeyView
                {
                    Key = key,
                    Label = key == "del" ? "退格" : key,
                    Css = key == "del" ? "digit del" : "digit",
                });
            }
            return list;
        }
    }

    public void OnBillTitleInput(string value) => _billTitle = value == null ? "" : value;
    public void OnBillDateInput(string value) => _billDateText = value == null ? "" : value;

    public void SetBillCategory(string name)
    {
        _billCategory = name;
        _problem = "";
    }

    public void PressKey(string key)
    {
        string s = _billAmount == null ? "" : _billAmount;
        if (key == "clear")
        {
            s = "";
        }
        else if (key == "del")
        {
            s = s.Length > 0 ? s.Substring(0, s.Length - 1) : "";
        }
        else if (key == ".")
        {
            if (!s.Contains(".")) s = s.Length == 0 ? "0." : s + ".";
        }
        else
        {
            int dot = s.IndexOf('.');
            if ((dot < 0 && s.Length == 6) || (dot >= 0 && s.Length - dot > 2))
            {
                Explain("最多 6 位整数和两位小数。");
                return;
            }
            s = s == "0" ? key : s + key;
        }
        _problem = "";
        _billAmount = s;
    }

    public void ClearBillAmount() => PressKey("clear");

    public void SubmitBill()
    {
        if (_sheet != "bill") return;
        DateTime now = DateTime.Now;
        string title = _billTitle == null ? "" : _billTitle.Trim();
        if (title.Length > 24)
        {
            Explain("用途最多 24 个字。");
            return;
        }
        decimal? parsed = MoneyInput.ReadAmount(_billAmount);
        if (!parsed.HasValue)
        {
            Explain("金额须为 0.01 至 999999 元，最多两位小数。");
            return;
        }
        DateTime? day = ParseDateOnly(_billDateText);
        DateTime earliest = new DateTime(1900, 1, 1);
        if (!day.HasValue || day.Value < earliest || day.Value > now.Date)
        {
            Explain("日期请按 YYYY-MM-DD 填写 1900 年以来且不晚于今天的有效日期。");
            return;
        }
        bool validCategory = false;
        for (int i = 0; i < SpendingCategories.All.Length; i++) if (SpendingCategories.All[i] == _billCategory) validCategory = true;
        if (!validCategory)
        {
            Explain("请选择有效的支出分类。");
            return;
        }
        Item? original = _billEditId != "" ? FindEntry(_billEditId) : null;
        if (_billEditId != "" && (original == null || original.Type != Kind.Bill))
        {
            Explain("找不到原记录，请关闭表单后重试。");
            return;
        }
        int hour = original != null ? original.When.Hour : now.Hour;
        int minute = original != null ? original.When.Minute : now.Minute;
        int second = original != null ? original.When.Second : now.Second;
        DateTime when = new DateTime(day.Value.Year, day.Value.Month, day.Value.Day, hour, minute, second);
        Item bill = new Item
        {
            Id = original != null ? original.Id : Guid.NewGuid(),
            Type = Kind.Bill,
            Title = title.Length == 0 ? _billCategory : title,
            When = when,
            Cost = parsed.Value,
            Category = _billCategory,
            MealId = original != null ? original.MealId : _billMealId,
        };
        int oldLevel = _club.Pig.Level;
        if (original != null)
        {
            int index = FindIndexById(original.Id.ToString());
            if (index >= 0) _club.Entries[index] = bill;
            _filedWasEdit = true;
        }
        else
        {
            _club.Entries.Insert(0, bill);
            _filedWasEdit = false;
            _club.Pig.Credit(Kind.Bill, now);
        }
        SortEntriesDescending();
        _entryId = bill.Id.ToString();
        _bucket = -1;
        _limit = 20;
        _anchor = bill.When;
        Save();
        SetGesture(_club.Pig.Level > oldLevel ? "promote" : "expense");
        ShowSheet("filed", false);
    }

    public string FiledTitle => _filedWasEdit ? "支出已更正" : "已入账";
    public string FiledAmount
    {
        get
        {
            Item? item = FindEntry(_entryId);
            return item == null ? "¥ 0.00" : CashText(item.Cost);
        }
    }
    public string FiledDetail
    {
        get
        {
            Item? item = FindEntry(_entryId);
            if (item == null) return "";
            return item.Title + " · " + item.Category;
        }
    }
    public string FiledNote
    {
        get
        {
            Item? item = FindEntry(_entryId);
            if (item == null) return "记账回执已归档。";
            return item.MealId != "" ? "用餐批文和记账回执已分别归档。" : "记账回执已归档。";
        }
    }

    public void FiledViewLedger()
    {
        GoTab("ledger");
    }

    public void FiledGoHome()
    {
        GoTab("home");
    }

    private static DateTime? ParseDateOnly(string text)
    {
        if (text == null) return null;
        string s = text.Trim();
        if (s.Length != 10 || s[4] != '-' || s[7] != '-') return null;
        int y;
        int m;
        int d;
        if (!int.TryParse(s.Substring(0, 4), out y)) return null;
        if (!int.TryParse(s.Substring(5, 2), out m)) return null;
        if (!int.TryParse(s.Substring(8, 2), out d)) return null;
        try
        {
            return new DateTime(y, m, d);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static DateTime? ParseMinuteText(string text)
    {
        if (text == null) return null;
        string s = text.Trim();
        if (s.Length != 16 || s[4] != '-' || s[7] != '-' || s[10] != ' ' || s[13] != ':') return null;
        int y;
        int mo;
        int d;
        int h;
        int mi;
        if (!int.TryParse(s.Substring(0, 4), out y)) return null;
        if (!int.TryParse(s.Substring(5, 2), out mo)) return null;
        if (!int.TryParse(s.Substring(8, 2), out d)) return null;
        if (!int.TryParse(s.Substring(11, 2), out h)) return null;
        if (!int.TryParse(s.Substring(14, 2), out mi)) return null;
        if (h < 0 || h > 23 || mi < 0 || mi > 59) return null;
        try
        {
            return new DateTime(y, mo, d, h, mi, 0);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static int ParseHm(string text)
    {
        if (text == null) return -1;
        string s = text.Trim();
        if (s.Length != 5 || s[2] != ':') return -1;
        int h;
        int m;
        if (!int.TryParse(s.Substring(0, 2), out h)) return -1;
        if (!int.TryParse(s.Substring(3, 2), out m)) return -1;
        if (h < 0 || h > 23 || m < 0 || m > 59) return -1;
        return h * 60 + m;
    }

    private static DateTime MinuteOf(DateTime value) => new DateTime(value.Year, value.Month, value.Day, value.Hour, value.Minute, 0);

    // ------------------------------------------------------------------ entries / receipts

    private Item? FindEntry(string id)
    {
        if (id == null || id.Length == 0) return null;
        for (int i = 0; i < _club.Entries.Count; i++)
        {
            if (_club.Entries[i].Id.ToString() == id) return _club.Entries[i];
        }
        return null;
    }

    private int FindIndexById(string id)
    {
        for (int i = 0; i < _club.Entries.Count; i++)
        {
            if (_club.Entries[i].Id.ToString() == id) return i;
        }
        return -1;
    }

    private Item? CurrentEntry() => FindEntry(_entryId);

    private void SortEntriesDescending()
    {
        for (int i = 1; i < _club.Entries.Count; i++)
        {
            Item current = _club.Entries[i];
            int j = i - 1;
            while (j >= 0 && _club.Entries[j].When < current.When)
            {
                _club.Entries[j + 1] = _club.Entries[j];
                j--;
            }
            _club.Entries[j + 1] = current;
        }
    }

    private void AddEntryInternal(Item item, string gesture, DateTime creditAt)
    {
        int oldLevel = _club.Pig.Level;
        _club.Entries.Insert(0, item);
        _club.Pig.Credit(item.Type, creditAt);
        SortEntriesDescending();
        int newLevel = _club.Pig.Level;
        SetGesture(newLevel > oldLevel ? "promote" : gesture);
    }

    private static string ResultText(Item e, bool privacy)
    {
        if (e.Type == Kind.Bill) return privacy ? AmountText(e.Cost) : CashText(e.Cost);
        if (e.Type == Kind.Meal) return "准予开饭";
        if (e.Type == Kind.Rest) return Clock(e.Seconds);
        if (e.Type == Kind.Sleep) return SleepSlip.Span(e.Minutes);
        return e.Minutes + " 分钟";
    }

    private static string AmountText(decimal amount)
    {
        return "¥ ••••";
    }

    private static string CashText(decimal amount) => "¥ " + amount.ToString("0.00");

    private static string DateLabel(DateTime day)
    {
        if (day.Date == DateTime.Today) return "今天";
        if (day.Date == DateTime.Today.AddDays(-1)) return "昨天";
        return day.ToString("M月d日");
    }

    private static string KindKey(Kind kind)
    {
        switch (kind)
        {
            case Kind.Meal: return "meal";
            case Kind.Focus: return "focus";
            case Kind.Bill: return "bill";
            case Kind.Rest: return "rest";
            case Kind.Sleep: return "sleep";
            default: return "";
        }
    }

    private static ReceiptRow MakeRow(Item e, bool privacy)
    {
        return new ReceiptRow
        {
            Key = e.Id.ToString(),
            Id = e.Id.ToString(),
            Title = e.Title,
            Subtitle = KindInfo.Office(e.Type) + " · " + DateLabel(e.When) + " " + e.When.ToString("HH:mm"),
            Result = ResultText(e, privacy),
            ResultCss = e.Type == Kind.Meal ? "chop" : (e.Type == Kind.Bill ? "paid" : "result"),
            ImagePath = KindInfo.Image(e.Type, e.Category),
        };
    }

    private static List<ReceiptRow> BuildRows(List<Item> source, bool privacy, int limit)
    {
        var rows = new List<ReceiptRow>();
        int count = 0;
        for (int i = 0; i < source.Count; i++)
        {
            if (limit > 0 && count >= limit) break;
            rows.Add(MakeRow(source[i], privacy));
            count++;
        }
        return rows;
    }

    public void OpenReceiptById(string id)
    {
        Item? entry = FindEntry(id);
        if (entry == null)
        {
            Hint("找不到这份回执。");
            return;
        }
        _entryId = id;
        ShowSheet("receipt", true);
    }

    public void ReceiptKeepAction()
    {
        BackSheet();
    }

    public bool ReceiptIsMeal
    {
        get
        {
            Item? e = CurrentEntry();
            return e != null && e.Type == Kind.Meal;
        }
    }

    public bool ReceiptIsGeneric
    {
        get
        {
            Item? e = CurrentEntry();
            return e != null && e.Type != Kind.Meal;
        }
    }

    public string ReceiptDish => CurrentEntry() == null ? "" : CurrentEntry()!.Title;
    public string ReceiptDishImage => CurrentEntry() == null ? "/assets/Dishes/cover.svg" : PigArt.Dish(CurrentEntry()!.Title);
    public string ReceiptMealFine
    {
        get
        {
            Item? e = CurrentEntry();
            return e == null ? "" : "签批时间 " + e.When.ToString("yyyy年MM月dd日 HH:mm");
        }
    }
    public string ReceiptSalute
    {
        get
        {
            Item? e = CurrentEntry();
            return e == null ? "" : _club.Name + "同志：经研究，批准本餐食用。";
        }
    }
    public string ReceiptMealFoot => "本批复仅作为用餐凭证，不作为支出入账。";
    public string ReceiptPaperTitle
    {
        get
        {
            Item? e = CurrentEntry();
            return e == null ? "" : "猪事管理局" + KindInfo.Office(e.Type);
        }
    }
    public string ReceiptFine
    {
        get
        {
            Item? e = CurrentEntry();
            return e == null ? "" : e.When.ToString("yyyy-MM-dd HH:mm");
        }
    }
    public string ReceiptResult
    {
        get
        {
            Item? e = CurrentEntry();
            return e == null ? "" : ResultText(e, _club.HideHallAmounts);
        }
    }
    public string ReceiptNote
    {
        get
        {
            Item? e = CurrentEntry();
            if (e == null) return "";
            if (e.Type == Kind.Rest) return "估算工资 " + CashText(e.EstimatedPay) + "，不计入账本。";
            if (e.Type == Kind.Focus) return "专注已完成，准予休息。";
            if (e.Type == Kind.Sleep) return SleepSlip.Note(e);
            if (e.Type == Kind.Bill) return e.Category + " · 已入账";
            return "签章回执已归档。";
        }
    }
    public string ReceiptSealImage
    {
        get
        {
            Item? e = CurrentEntry();
            if (e == null) return "/assets/seal.svg";
            if (e.Type == Kind.Meal) return "/assets/approved.svg";
            if (e.Type == Kind.Sleep) return "/assets/sleep-seal.svg";
            return "/assets/seal.svg";
        }
    }

    private bool HasLinkedBill(Item meal)
    {
        string mealId = meal.Id.ToString();
        for (int i = 0; i < _club.Entries.Count; i++)
        {
            Item e = _club.Entries[i];
            if (e.Type == Kind.Bill && e.MealId == mealId) return true;
        }
        return false;
    }

    public bool ReceiptCanEditBill => CurrentEntry() != null && CurrentEntry()!.Type == Kind.Bill;
    public bool ReceiptCanEditSleep => CurrentEntry() != null && CurrentEntry()!.Type == Kind.Sleep && !Sleeping;
    public bool ReceiptCanMealBill => CurrentEntry() != null && CurrentEntry()!.Type == Kind.Meal;
    public bool ReceiptPrimaryKeep => !(ReceiptCanEditBill || ReceiptCanEditSleep || ReceiptCanMealBill);
    public string ReceiptMealBillLabel
    {
        get
        {
            Item? e = CurrentEntry();
            if (e == null) return "去记账";
            return HasLinkedBill(e) ? "查看支出" : "去记账";
        }
    }

    public void ReceiptOpenEditBill()
    {
        Item? e = CurrentEntry();
        if (e == null || e.Type != Kind.Bill) return;
        _billTitle = e.Title;
        _billAmount = e.Cost.ToString("0.00");
        _billCategory = e.Category;
        _billDateText = e.When.ToString("yyyy-MM-dd");
        _billEditId = e.Id.ToString();
        _billMealId = e.MealId;
        ShowSheet("bill", true);
    }

    public void ReceiptOpenMealBill()
    {
        Item? e = CurrentEntry();
        if (e == null || e.Type != Kind.Meal) return;
        string mealId = e.Id.ToString();
        for (int i = 0; i < _club.Entries.Count; i++)
        {
            Item row = _club.Entries[i];
            if (row.Type == Kind.Bill && row.MealId == mealId)
            {
                _entryId = row.Id.ToString();
                ShowSheet("receipt", false);
                return;
            }
        }
        PrepareBillFromMeal(e);
    }

    public void ReceiptOpenEditSleep()
    {
        Item? e = CurrentEntry();
        if (e == null || e.Type != Kind.Sleep || Sleeping) return;
        _sleepEditId = e.Id.ToString();
        _sleepFromPending = false;
        _sleepNap = e.IsNap;
        DateTime end = MinuteOf(e.When);
        DateTime start = end.AddMinutes(-e.Minutes);
        _sleepStartText = start.ToString("yyyy-MM-dd HH:mm");
        _sleepEndText = end.ToString("yyyy-MM-dd HH:mm");
        ShowSheet("wake", true);
    }

    public void PromptDelete()
    {
        if (CurrentEntry() == null) return;
        ShowSheet("delete", true);
    }

    public void ConfirmDelete()
    {
        Item? e = CurrentEntry();
        if (e == null)
        {
            ShowSheet("", false);
            return;
        }
        _club.Entries.Remove(e);
        _entryId = "";
        Save();
        ShowSheet("", false);
        Hint("回执已删除。");
    }

    // ------------------------------------------------------------------ ledger

    public Spending LedgerReport => new Spending(_club.Entries, _period, _anchor, DateTime.Today);

    private List<Bucket> DisplayBuckets()
    {
        Spending report = LedgerReport;
        var result = new List<Bucket>();
        if (_period == Period.Month)
        {
            Bucket[] bars = report.Bars;
            for (int i = 0; i < bars.Length; i += 7)
            {
                int end = i + 7;
                if (end > bars.Length) end = bars.Length;
                decimal amount = 0m;
                int count = 0;
                for (int j = i; j < end; j++)
                {
                    amount += bars[j].Amount;
                    count += bars[j].Count;
                }
                result.Add(new Bucket
                {
                    Range = LedgerInterval.Make(bars[i].Range.Start, bars[end - 1].Range.End),
                    Amount = amount,
                    Count = count,
                });
            }
        }
        else
        {
            result.AddRange(report.Bars);
        }
        return result;
    }

    private List<Item> FilteredLedgerBills()
    {
        Spending report = LedgerReport;
        if (_bucket < 0) return report.Bills;
        List<Bucket> buckets = DisplayBuckets();
        if (_bucket >= buckets.Count) return report.Bills;
        LedgerInterval range = buckets[_bucket].Range;
        var list = new List<Item>();
        for (int i = 0; i < report.Bills.Count; i++)
        {
            Item bill = report.Bills[i];
            if (range.Contains(bill.When)) list.Add(bill);
        }
        return list;
    }

    public List<FilterOption> PeriodOptions
    {
        get
        {
            var list = new List<FilterOption>();
            string[] labels = new string[] { "周", "月", "年" };
            for (int i = 0; i < labels.Length; i++)
            {
                list.Add(new FilterOption
                {
                    Key = labels[i],
                    Value = i.ToString(),
                    Index = i,
                    Label = labels[i],
                    Css = (int)_period == i ? "option chosen" : "option",
                });
            }
            return list;
        }
    }

    public string LedgerLabel => LedgerReport.Label;
    public bool LedgerCanNext => !LedgerReport.Current;

    public int LedgerBillCount => FilteredLedgerBills().Count;

    public string LedgerTotalText
    {
        get
        {
            decimal total = 0m;
            List<Item> bills = FilteredLedgerBills();
            for (int i = 0; i < bills.Count; i++) total += bills[i].Cost;
            return CashText(total);
        }
    }

    public List<ChartBarView> LedgerBars
    {
        get
        {
            List<Bucket> buckets = DisplayBuckets();
            decimal peak = 0.01m;
            for (int i = 0; i < buckets.Count; i++) if (buckets[i].Amount > peak) peak = buckets[i].Amount;
            var views = new List<ChartBarView>();
            for (int i = 0; i < buckets.Count; i++)
            {
                Bucket bar = buckets[i];
                int height = (int)(85m * bar.Amount / peak);
                if (height < 2) height = 2;
                bool selected = _bucket < 0 ? bar.Range.Contains(DateTime.Today) : _bucket == i;
                string label;
                if (_period == Period.Week) label = "一二三四五六日".Substring(i % 7, 1);
                else if (_period == Period.Year) label = (i + 1).ToString() + "月";
                else label = bar.Range.Start.Day.ToString() + "日";
                views.Add(new ChartBarView
                {
                    Key = i.ToString(),
                    Index = i,
                    Label = label,
                    AmountText = bar.Amount > 0m ? bar.Amount.ToString("0.##") : "",
                    HeightStyle = "height:" + height + "px",
                    Css = selected ? "bar selected" : "bar",
                });
            }
            return views;
        }
    }

    public List<SliceView> SliceViews
    {
        get
        {
            Spending report = LedgerReport;
            var list = new List<SliceView>();
            for (int i = 0; i < report.Slices.Length; i++)
            {
                Slice slice = report.Slices[i];
                decimal percent = report.Total == 0m ? 0m : slice.Amount * 100m / report.Total;
                decimal width = percent;
                if (slice.Amount > 0m && width < 2m) width = 2m;
                string share = slice.Amount > 0m && percent < 0.1m ? "<0.1%" : percent.ToString("0.#") + "%";
                list.Add(new SliceView
                {
                    Key = slice.Name,
                    Name = slice.Name,
                    AmountText = CashText(slice.Amount),
                    ShareText = share,
                    WidthStyle = "width:" + width.ToString("0.##") + "%",
                });
            }
            return list;
        }
    }

    public List<ReceiptRow> LedgerRows => BuildRows(FilteredLedgerBills(), false, _limit);
    public bool LedgerHasMore => FilteredLedgerBills().Count > _limit;
    public bool LedgerEmpty => FilteredLedgerBills().Count == 0;
    public bool HasBucketFilter => _bucket >= 0;

    public void PrevPeriod()
    {
        MovePeriod(-1);
    }

    public void NextPeriod()
    {
        MovePeriod(1);
    }

    public void SelectPeriod(int index)
    {
        if (index < 0 || index > 2) return;
        _period = (Period)index;
        _anchor = DateTime.Today;
        _bucket = -1;
        _limit = 20;
        _problem = "";
    }

    public void MovePeriod(int direction)
    {
        if (direction > 0 && LedgerReport.Current) return;
        if (_period == Period.Week) _anchor = _anchor.AddDays(7 * direction);
        else if (_period == Period.Month) _anchor = _anchor.AddMonths(direction);
        else _anchor = _anchor.AddYears(direction);
        _bucket = -1;
        _limit = 20;
        _problem = "";
    }

    public void ResetPeriod()
    {
        _anchor = DateTime.Today;
        _bucket = -1;
        _limit = 20;
    }

    public void SelectBucket(int index)
    {
        _bucket = _bucket == index ? -1 : index;
        _limit = 20;
    }

    public void ClearBucket()
    {
        _bucket = -1;
        _limit = 20;
    }

    public void LoadMore()
    {
        _limit += 20;
    }

    // ------------------------------------------------------------------ archive

    public List<FilterOption> ArchiveFilterOptions
    {
        get
        {
            string[] values = new string[] { "all", "meal", "focus", "bill", "rest", "sleep" };
            string[] labels = new string[] { "全部", "选餐", "专注", "支出", "摸鱼", "睡务" };
            var list = new List<FilterOption>();
            for (int i = 0; i < values.Length; i++)
            {
                list.Add(new FilterOption
                {
                    Key = values[i],
                    Value = values[i],
                    Label = labels[i],
                    Css = _archiveFilter == values[i] ? "option chosen" : "option",
                });
            }
            return list;
        }
    }

    private List<Item> FilteredArchive()
    {
        var list = new List<Item>();
        for (int i = 0; i < _club.Entries.Count; i++)
        {
            Item e = _club.Entries[i];
            if (_archiveFilter == "all" || _archiveFilter == KindKey(e.Type)) list.Add(e);
        }
        return list;
    }

    public List<ReceiptRow> ArchiveRows => BuildRows(FilteredArchive(), true, _limit);
    public bool ArchiveHasMore => FilteredArchive().Count > _limit;
    public bool ArchiveEmpty => FilteredArchive().Count == 0;
    public string ArchiveCountText => "共 " + FilteredArchive().Count + " 份回执";

    public void SetArchiveFilter(string value)
    {
        _archiveFilter = value == null ? "all" : value;
        _limit = 20;
    }

    public void OpenArchive()
    {
        _archiveFilter = "all";
        _limit = 20;
        ShowSheet("archive", false);
    }

    public void OpenArchiveFromHome()
    {
        _archiveFilter = "all";
        _limit = 20;
        ShowSheet("archive", false);
    }

    public void OpenArchiveFromMine()
    {
        _archiveFilter = "all";
        _limit = 20;
        ShowSheet("archive", false);
    }

    // ------------------------------------------------------------------ member / rename / pass

    public string MemberName => _club.Name;
    public string MemberNumber => _club.Number;
    public string MemberJoined => _club.Joined.ToString("yyyy.MM.dd");

    public void OpenPass()
    {
        ShowSheet("pass", false);
    }

    public void OpenRenameMine()
    {
        _nameIsPet = false;
        _nameInput = _club.Name;
        _problem = "";
        ShowSheet("rename", true);
    }

    public void OpenPetRename()
    {
        _nameIsPet = true;
        _nameInput = _club.Pig.Name;
        _problem = "";
        ShowSheet("petname", true);
    }

    public void OnNameInput(string value) => _nameInput = value == null ? "" : value;
    public string NameInputValue => _nameInput;
    public string RenameLabel => _nameIsPet ? "保存昵称" : "保存会员昵称";

    public void CommitName()
    {
        string s = _nameInput == null ? "" : _nameInput.Trim();
        int limit = _nameIsPet ? 6 : 10;
        if (s.Length == 0 || s.Length > limit)
        {
            Explain("请填写 1 至 " + limit + " 个字。");
            return;
        }
        if (_nameIsPet) _club.Pig.Name = s;
        else _club.Name = s;
        Save();
        BackSheet();
        Hint("名字已更新。");
    }

    // ------------------------------------------------------------------ pet

    private string UsualGesture()
    {
        if (Sleeping) return "sleep";
        if (_restActive) return "rest";
        if (_focusActive) return "work";
        return "idle";
    }

    private void SetGesture(string gesture)
    {
        _gesture = gesture;
        _gestureToken++;
        int token = _gestureToken;
        _ = ResetGestureAsync(token);
    }

    private async Task ResetGestureAsync(int token)
    {
        await Task.Delay(2500);
        if (token != _gestureToken) return;
        string next = UsualGesture();
        if (_gesture != next)
        {
            _gesture = next;
            Invalidate();
        }
    }

    private static string PosePropImage(string gesture)
    {
        if (gesture == "feed") return "/assets/pet-apple.svg";
        if (gesture == "work") return "/assets/pet-book.svg";
        if (gesture == "rest") return "/assets/pet-fish.svg";
        if (gesture == "meal") return "/assets/pet-rice.svg";
        if (gesture == "expense") return "/assets/pet-ledger.svg";
        if (gesture == "complete") return "/assets/pet-stopwatch.svg";
        if (gesture == "promote") return "/assets/pet-medal.svg";
        if (gesture == "sleep") return "/assets/pet-sun.svg";
        if (gesture == "pat") return "/assets/pet-sun.svg";
        return "";
    }

    public string PetName => _club.Pig.Name;
    public string PetCoinsText => _club.Pig.Coins + " 猪币";
    public string PetLevelLine => "Lv." + _club.Pig.Level + "　" + _club.Pig.Rank;
    public string PetXpText => (_club.Pig.Experience % PigProfile.LevelSize) + " / " + PigProfile.LevelSize + " 经验";
    public string PetXpStyle => "width:" + (_club.Pig.Experience % PigProfile.LevelSize) * 100 / PigProfile.LevelSize + "%";
    public string PetFullnessText => _club.Pig.Fullness(DateTime.Now).ToString() + "%";
    public string PetFullnessStyle => "width:" + _club.Pig.Fullness(DateTime.Now) + "%";
    public string PetGestureClass
    {
        get
        {
            bool hop = _gesture != UsualGesture() && !_club.ReduceMotion;
            return hop ? "pet-art pet-hop" : "pet-art";
        }
    }
    public string PetPropImage => PosePropImage(_gesture);
    public bool HasPetProp => PetPropImage != "";

    public string PetMoodText
    {
        get
        {
            string g = _gesture;
            if (g == "pat") return "收到摸头申请，准予再摸一次。";
            if (g == "feed") return "苹果已签收，果核已归档。";
            if (g == "promote") return "升职啦！现在是" + _club.Pig.Rank + "。";
            if (g == "rest") return "一起摸会儿鱼。";
            if (g == "complete") return "回执已盖章，辛苦啦！";
            if (g == "wake") return "睡醒啦，伸个懒腰。";
            if (g == "meal") return "准予开饭！";
            if (g == "expense") return "账目已核对。";
            if (g == "work") return "正在陪你专注。";
            if (g == "sleep") return "嘘，正在休息。";
            return "轻点小猪，摸摸头。";
        }
    }

    public List<BadgeView> PetBadges
    {
        get
        {
            var list = new List<BadgeView>();
            List<PigBadge> badges = _club.Pig.Badges;
            for (int i = 0; i < badges.Count; i++)
            {
                PigBadge b = badges[i];
                list.Add(new BadgeView
                {
                    Key = i.ToString(),
                    Title = b.Title,
                    Status = b.Unlocked ? "已达成" : b.Goal,
                    ImagePath = b.ImagePath,
                    Css = b.Unlocked ? "badge unlocked" : "badge",
                });
            }
            return list;
        }
    }

    public void PatPet() => TouchPet(false);
    public void FeedPet() => TouchPet(true);
    public void OpenPetRenameFromPage() => OpenPetRename();

    private void TouchPet(bool feed)
    {
        DateTime now = DateTime.Now;
        PigProfile pig = _club.Pig;
        int oldLevel = pig.Level;
        if (feed)
        {
            string? why = pig.Feed(now);
            if (why != null)
            {
                Hint(why);
                return;
            }
        }
        else
        {
            pig.Pat(now);
        }
        Save();
        string gesture = pig.Level > oldLevel ? "promote" : (feed ? "feed" : "pat");
        SetGesture(gesture);
    }

    public void ToggleReactionTips()
    {
        _club.Pig.ReactionTips = !_club.Pig.ReactionTips;
        Save();
    }

    // ------------------------------------------------------------------ sleep

    public string NapChoiceCss(int value) => _club.Sleep.NapMinutes == value ? "option chosen" : "option";
    public string SleepNapLabel => _nap ? "午休" : "夜间";
    public string SleepTitle => Sleeping ? SleepNapLabel + "已登记" : (_nap ? "午间小憩登记" : "夜间睡眠登记");

    public string SleepNote
    {
        get
        {
            if (Sleeping)
            {
                SleepRequest req = _club.Sleep.Pending!;
                return req.Started.ToString("M月d日 HH:mm") + " 开始";
            }
            return _nap ? "午休结束后确认实际起床时间。" : "次日确认实际起床时间。";
        }
    }

    public string SleepCountdown
    {
        get
        {
            if (!Sleeping) return "";
            SleepRequest req = _club.Sleep.Pending!;
            if (!req.Nap) return "";
            DateTime deadline = req.Started.AddMinutes(req.Minutes);
            DateTime now = DateTime.Now;
            if (now >= deadline) return "午休时间已到，等待确认起床。";
            int seconds = (int)(deadline - now).TotalSeconds;
            return "还剩 " + Clock(seconds);
        }
    }

    public bool HasSleepCountdown => SleepCountdown != "";

    public string SleepBedCss => _nap ? "bed day" : "bed";
    public string SleepBedLabel => Sleeping ? "我醒了" : (_nap ? "开始午休" : "我要睡觉");
    public string SleepBedButtonCss => _nap ? "tap action primary" : "tap action gold";
    public bool ShowNapChoices => !Sleeping && _nap;
    public bool ShowSleepWithdraw => Sleeping;
    public bool ShowSleepMakeup => !Sleeping;
    public bool SleepingNow => Sleeping;
    public bool SleepNapNow => _nap;

    public List<ModeOption> SleepModes
    {
        get
        {
            var list = new List<ModeOption>();
            list.Add(new ModeOption { Key = "night", Value = "night", Label = "夜间睡眠", Css = !_nap ? "option chosen" : "option" });
            list.Add(new ModeOption { Key = "nap", Value = "nap", Label = "午休", Css = _nap ? "option chosen" : "option" });
            return list;
        }
    }

    public List<FocusPresetView> NapOptions
    {
        get
        {
            var list = new List<FocusPresetView>();
            int[] values = new int[] { 10, 20, 30 };
            for (int i = 0; i < values.Length; i++)
            {
                int value = values[i];
                list.Add(new FocusPresetView { Key = value.ToString(), Value = value, Label = value + " 分钟", Css = _club.Sleep.NapMinutes == value ? "option chosen" : "option" });
            }
            return list;
        }
    }

    public List<ReceiptRow> SleepRows
    {
        get
        {
            var rows = new List<ReceiptRow>();
            int count = 0;
            for (int i = 0; i < _club.Entries.Count && count < 5; i++)
            {
                if (_club.Entries[i].Type != Kind.Sleep) continue;
                rows.Add(MakeRow(_club.Entries[i], true));
                count++;
            }
            return rows;
        }
    }

    public bool HasSleepRows => _club.Entries.Any(e => e.Type == Kind.Sleep);

    public void OpenSleepSheet()
    {
        if (_club.Sleep.Pending != null) _nap = _club.Sleep.Pending.Nap;
        ShowSheet("sleep", false);
    }

    public void SetSleepMode(string mode)
    {
        if (Sleeping) return;
        _nap = mode == "nap";
        _problem = "";
    }

    public void SetNapMinutes(int minutes)
    {
        if (minutes != 10 && minutes != 20 && minutes != 30) return;
        _club.Sleep.NapMinutes = minutes;
        Save();
    }

    public void SleepBedAction()
    {
        if (Sleeping)
        {
            OpenWakeFromPending();
            return;
        }
        if (ActiveTimer)
        {
            Explain("请先结束当前计时再登记睡眠。");
            return;
        }
        DateTime now = DateTime.Now;
        _club.Sleep.Start(now, _nap, _club.Sleep.NapMinutes);
        Save();
        SetGesture("sleep");
        Hint(_nap ? "午休已登记，到点后请确认。" : "睡务已登记，晚安。");
    }

    public void PromptWithdraw()
    {
        if (!Sleeping) return;
        ShowSheet("withdraw", true);
    }

    public void ConfirmWithdraw()
    {
        if (!Sleeping) return;
        _club.Sleep.Finish(DateTime.Now);
        Save();
        ShowSheet("", false);
        SetGesture("idle");
        Hint("已撤销本次睡眠登记。");
    }

    private void OpenWakeFromPending()
    {
        SleepRequest? req = _club.Sleep.Pending;
        if (req == null) return;
        _sleepEditId = "";
        _sleepFromPending = true;
        _sleepNap = req.Nap;
        DateTime end = MinuteOf(DateTime.Now);
        DateTime start = MinuteOf(req.Started);
        _sleepStartText = start.ToString("yyyy-MM-dd HH:mm");
        _sleepEndText = end.ToString("yyyy-MM-dd HH:mm");
        ShowSheet("wake", true);
    }

    public void OpenMakeupSleep()
    {
        if (Sleeping) return;
        _sleepEditId = "";
        _sleepFromPending = false;
        _sleepNap = _nap;
        DateTime end = MinuteOf(DateTime.Now);
        DateTime start = end.AddMinutes(_nap ? -20 : -480);
        _sleepStartText = start.ToString("yyyy-MM-dd HH:mm");
        _sleepEndText = end.ToString("yyyy-MM-dd HH:mm");
        ShowSheet("wake", true);
    }

    public string SleepStartValue => _sleepStartText;
    public string SleepEndValue => _sleepEndText;
    public string SleepWakeTitle => _sleepEditId != "" ? "更正睡眠时间" : (Sleeping || _sleepFromPending ? "确认实际起床时间" : "补记睡眠时间");
    public string SleepWakeHint => (Sleeping || _sleepFromPending) ? "已带入登记时的时间，请按实际起床时间修改。" : "补记会按实际时间保存，不会再次发放当日猪币。";
    public string SleepWakeButton => _sleepEditId != "" ? "保存更正" : (Sleeping || _sleepFromPending ? "确认并归档" : "保存补记");
    public string SleepWakeNapText => _sleepNap ? "午休" : "夜间睡眠";

    public void OnSleepStartInput(string value) => _sleepStartText = value == null ? "" : value;
    public void OnSleepEndInput(string value) => _sleepEndText = value == null ? "" : value;

    public void FillSleepEndNow()
    {
        _sleepEndText = MinuteOf(DateTime.Now).ToString("yyyy-MM-dd HH:mm");
    }

    public void ConfirmWake()
    {
        DateTime? start = ParseMinuteText(_sleepStartText);
        DateTime? end = ParseMinuteText(_sleepEndText);
        if (!start.HasValue || !end.HasValue)
        {
            Explain("时间格式请按 YYYY-MM-DD HH:mm 填写。");
            return;
        }
        DateTime now = DateTime.Now;
        SleepValidation validation = SleepRules.Validate(_club.Entries, start.Value, end.Value, now, _sleepEditId);
        if (validation.Field != -1)
        {
            Explain(validation.Error);
            return;
        }
        if (_sleepFromPending != Sleeping)
        {
            Explain("睡眠状态已变化，请重新打开。");
            return;
        }
        if (_sleepFromPending && _club.Sleep.Pending != null && _club.Sleep.Pending.Nap != _sleepNap)
        {
            Explain("待确认申请已变化，请重新打开。");
            return;
        }
        Item? original = _sleepEditId != "" ? FindEntry(_sleepEditId) : null;
        if (_sleepEditId != "" && (original == null || original.Type != Kind.Sleep))
        {
            Explain("找不到原睡眠记录，请关闭后重试。");
            return;
        }
        int minutes = (int)(end.Value - start.Value).TotalMinutes;
        Item item = new Item
        {
            Id = original != null ? original.Id : Guid.NewGuid(),
            Type = Kind.Sleep,
            Title = _sleepNap ? "午休" : "夜间睡眠",
            When = end.Value,
            Minutes = minutes,
            IsNap = _sleepNap,
        };
        if (original != null)
        {
            int index = FindIndexById(original.Id.ToString());
            if (index >= 0) _club.Entries[index] = item;
        }
        else
        {
            _club.Entries.Insert(0, item);
        }
        if (_sleepFromPending)
        {
            _club.Sleep.Finish(now);
        }
        if (original == null)
        {
            _club.Pig.Credit(Kind.Sleep, now);
        }
        SortEntriesDescending();
        Save();
        _entryId = item.Id.ToString();
        SetGesture(_sleepFromPending ? "wake" : "idle");
        ShowSheet("receipt", false);
    }

    // ------------------------------------------------------------------ annual report

    public void OpenAnnual()
    {
        _year = DateTime.Today.Year;
        ShowSheet("annual", false);
    }

    private AnnualReport Annual => new AnnualReport(_club.Entries, _year);
    public string AnnualYear => _year + "年";
    public bool AnnualCanNext => _year < DateTime.Today.Year;
    public string AnnualTitle => Annual.Title;
    public string AnnualCountText => _club.Name + "，今年共归档 " + Annual.Count + " 份回执。";
    public string AnnualMealsText => Annual.Meals + " 次";
    public string AnnualFocusText => SleepSlip.Span(Annual.FocusMinutes);
    public string AnnualSpendingText => _club.HideHallAmounts ? AmountText(Annual.SpendingTotal) : CashText(Annual.SpendingTotal);
    public string AnnualRestText => Clock(Annual.RestSeconds);
    public string AnnualSleepText => SleepSlip.Span(Annual.NightMinutes + Annual.NapMinutes);
    public string AnnualFavoriteText => Annual.Favorite == "" ? "暂无" : Annual.Favorite + " ×" + Annual.FavoriteCount;

    public void PrevYear()
    {
        if (_year > 1900) _year--;
    }

    public void NextYear()
    {
        if (_year < DateTime.Today.Year) _year++;
    }

    // ------------------------------------------------------------------ settings (mine)

    public bool HideAmountsOn => _club.HideHallAmounts;
    public bool AvoidRepeatsOn => _club.AvoidRepeats;
    public bool DarkModeOn => _club.DarkMode;
    public bool ReduceMotionOn => _club.ReduceMotion;
    public bool NotifyFocusOn => _club.NotifyFocus;
    public bool NotifyNapOn => _club.Sleep.Notify;
    public bool RemindOn => _club.Sleep.Remind;
    public bool ReactionTipsOn => _club.Pig.ReactionTips;
    public string BedtimeLabel => "就寝提醒时间　" + _club.Sleep.ReminderText;
    public string BedTimeValue => _bedTimeInput;
    public static string OnOff(bool on) => on ? "已开启" : "已关闭";
    public static string SwitchCss(bool on) => on ? "switch on" : "switch";

    public void ToggleAvoidRepeats()
    {
        _club.AvoidRepeats = !_club.AvoidRepeats;
        Save();
    }

    public void ToggleDarkMode()
    {
        _club.DarkMode = !_club.DarkMode;
        Save();
    }

    public void ToggleReduceMotion()
    {
        _club.ReduceMotion = !_club.ReduceMotion;
        Save();
    }

    public void ToggleNotifyFocus()
    {
        _club.NotifyFocus = !_club.NotifyFocus;
        Save();
    }

    public void ToggleNotifyNap()
    {
        _club.Sleep.Notify = !_club.Sleep.Notify;
        Save();
    }

    public void ToggleRemind()
    {
        _club.Sleep.Remind = !_club.Sleep.Remind;
        _club.Sleep.Plan(DateTime.Now);
        Save();
    }

    public void OpenBedtime()
    {
        _bedTimeInput = _club.Sleep.ReminderText;
        _problem = "";
        ShowSheet("bedtime", true);
    }

    public void OnBedTimeInput(string value) => _bedTimeInput = value == null ? "" : value;

    public void SaveBedtime()
    {
        int minutes = ParseHm(_bedTimeInput);
        if (minutes < 0)
        {
            Explain("请按 HH:mm 填写 24 小时制时间，例如 23:00。");
            return;
        }
        _club.Sleep.ReminderMinutes = minutes;
        _club.Sleep.Plan(DateTime.Now);
        Save();
        BackSheet();
        Hint("就寝提醒时间已更新。");
    }

    public void OpenSettingsFromPet() => GoTab("mine");

    // ------------------------------------------------------------------ export / migration bridges

    public async Task ExportReceiptAsync()
    {
        Item? entry = CurrentEntry();
        if (entry == null) return;
        string title = entry.Type == Kind.Meal ? "用餐批文" : "签章回执";
        string subtitle = KindInfo.Office(entry.Type) + " · " + entry.When.ToString("yyyy-MM-dd HH:mm");
        string body = "事项：" + entry.Title + "\n结果：" + ReceiptResult + "\n备注：" + ReceiptNote;
        string fileName = "pigdesk-receipt-" + entry.When.ToString("yyyyMMdd-HHmm") + ".png";
        string path = await Wx.ExportCardPng(title, subtitle, body, fileName, true);
        if (string.IsNullOrEmpty(path))
        {
            Explain("回执图片生成失败，请稍后重试。");
            return;
        }
        Hint("回执图片已保存。");
    }

    public async Task ExportMemberCardAsync()
    {
        string subtitle = "猪事管理局 · 证件办理处";
        string body = "姓名：" + _club.Name + "\n会员编号：" + _club.Number +
            "\n签发日期：" + _club.Joined.ToString("yyyy.MM.dd") +
            "\n发证机关：猪事管理局\n印章与条码均为虚构俱乐部装饰。";
        string path = await Wx.ExportCardPng("猪事俱乐部会员证", subtitle, body, "pigdesk-member-card.png", true);
        if (string.IsNullOrEmpty(path))
        {
            Explain("会员证图片生成失败，请稍后重试。");
            return;
        }
        Hint("会员证图片已保存。");
    }

    public async Task ExportAnnualAsync()
    {
        AnnualReport report = Annual;
        string subtitle = _club.Name + " · " + _year + " 年";
        string body = "年度称号：" + report.Title +
            "\n归档回执：" + report.Count + " 份" +
            "\n获批用餐：" + report.Meals + " 次" +
            "\n最常吃的菜：" + AnnualFavoriteText +
            "\n专注时长：" + AnnualFocusText +
            "\n累计支出：" + AnnualSpendingText +
            "\n摸鱼时长：" + AnnualRestText +
            "\n累计睡眠：" + AnnualSleepText +
            "\n夜晚数：" + report.Nights + " 晚 · 午休 " + report.NapCount + " 次";
        string path = await Wx.ExportCardPng("年度趣味报告", subtitle, body, "pigdesk-annual-" + _year + ".png", true);
        if (string.IsNullOrEmpty(path))
        {
            Explain("年度报告图片生成失败，请稍后重试。");
            return;
        }
        Hint("年度报告图片已保存。");
    }

    public async Task ExportSaveClipboardAsync()
    {
        await Wx.SetClipboard(Serialize());
        Hint("存档文本已复制到剪贴板。");
    }

    public async Task ImportFromClipboardAsync()
    {
        string text = await Wx.GetClipboard();
        ApplyImportedText(text);
    }

    public async Task ImportFromFileAsync()
    {
        string text = await Wx.ChooseTextFile("txt,json,save");
        ApplyImportedText(text);
    }

    public void ApplyImportedText(string text)
    {
        if (text == null || text.Trim().Length == 0)
        {
            Explain("未选择存档文件或剪贴板为空。");
            return;
        }
        string trimmed = text.Trim();
        Club? loaded = null;
        try
        {
            if (trimmed.StartsWith("{"))
            {
                loaded = PigImport.ParseLegacy(trimmed);
            }
            else if (trimmed.StartsWith("PIGDESK1"))
            {
                loaded = ParseClub(trimmed);
            }
            else
            {
                loaded = null;
            }
        }
        catch (Exception)
        {
            loaded = null;
        }
        if (loaded == null || loaded.Menu.Count == 0)
        {
            Explain("存档格式不正确，无法导入。");
            return;
        }
        _club = loaded;
        _focusActive = false;
        _focusPaused = false;
        _restActive = false;
        _restPaused = false;
        _focusTask = "";
        _restCarriedSeconds = 0;
        _entryId = "";
        _sheet = "";
        _trail.Clear();
        _period = Period.Week;
        _anchor = DateTime.Today;
        _bucket = -1;
        _limit = 20;
        _todayKey = DateTime.Today.ToString("yyyy-MM-dd");
        if (_club.Pig.LastMeal == DateTime.MinValue) _club.Pig.LastMeal = DateTime.Now;
        _club.Pig.ImportHistory(_club.Entries);
        RestoreBookmark(DateTime.Now);
        Save();
        Hint("存档已导入。");
    }
}
