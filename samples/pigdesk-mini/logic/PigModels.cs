using System;
using System.Collections.Generic;
using System.Linq;

namespace PigDeskMini;

// ---------------------------------------------------------------------------
// PigDesk data model (ported from PigDesk.Core / src/Core, MIT-compatible study port)
// Only the restricted C# subset supported by awa2wx is used here.
// ---------------------------------------------------------------------------

public enum Kind { Meal, Focus, Bill, Rest, Sleep }
public enum Period { Week, Month, Year }
public enum BillField { None, Title, Cost, Date, Category }

public static class PigTasks
{
    public const string Meal = "meal";
    public const string Focus = "focus";
    public const string Bill = "bill";
    public const string Rest = "rest";
    public const string Pat = "pat";
    public const string Sleep = "sleep";
}

public sealed class Item
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Kind Type { get; set; }
    public string Title { get; set; } = "";
    public DateTime When { get; set; }
    public decimal Cost { get; set; }
    public int Minutes { get; set; }
    public string Category { get; set; } = "";
    public long Seconds { get; set; }
    public decimal EstimatedPay { get; set; }
    public bool IsNap { get; set; }
    public string MealId { get; set; } = "";
}

public static class MoneyInput
{
    public const decimal Max = 999999m;

    // Returns null when invalid; otherwise the parsed positive amount (0.01..999999, max 2 decimals).
    public static decimal? ReadAmount(string text)
    {
        if (text == null) return null;
        string clean = text.Trim();
        if (clean.Length == 0) return null;
        int dot = clean.IndexOf('.');
        if (dot >= 0 && clean.Length - dot > 3) return null;
        if (dot == 0) return null;
        for (int i = 0; i < clean.Length; i++)
        {
            char c = clean[i];
            if (c == '.') continue;
            if (c < '0' || c > '9') return null;
        }
        decimal parsed;
        if (!decimal.TryParse(clean, out parsed)) return null;
        if (parsed <= 0m || parsed > Max) return null;
        return parsed;
    }

    // Hourly rate: blank means 0 (timer only). Returns null when invalid (negative, > Max or > 2 decimals).
    public static decimal? ReadRate(string text)
    {
        if (text == null) return 0m;
        string clean = text.Trim();
        if (clean.Length == 0) return 0m;
        int dot = clean.IndexOf('.');
        if (dot >= 0 && clean.Length - dot > 3) return null;
        if (dot == 0) return null;
        for (int i = 0; i < clean.Length; i++)
        {
            char c = clean[i];
            if (c == '.') continue;
            if (c < '0' || c > '9') return null;
        }
        decimal parsed;
        if (!decimal.TryParse(clean, out parsed)) return null;
        if (parsed < 0m || parsed > Max) return null;
        return parsed;
    }
}

public static class PigArt
{
    public static string Dish(string? name)
    {
        string n = name == null ? "" : name;
        if (n == "黄焖鸡米饭" || n == "黄焖鸡") return "/assets/Dishes/stew.svg";
        if (n == "海南鸡饭") return "/assets/Dishes/chicken.svg";
        if (n == "三鲜水饺" || n == "饺子" || n == "水饺") return "/assets/Dishes/dumplings.svg";
        if (n == "鲜肉小馄饨" || n == "馄饨" || n == "小馄饨") return "/assets/Dishes/wonton.svg";
        if (n == "照烧鸡腿饭") return "/assets/Dishes/drumstick.svg";
        if (n == "咖喱鸡排饭" || n == "咖喱饭") return "/assets/Dishes/curry.svg";
        if (n == "麻辣烫" || n == "火锅") return "/assets/Dishes/hotpot.svg";
        if (n == "番茄牛腩面") return "/assets/Dishes/tomato.svg";
        if (n.EndsWith("米线") || n.EndsWith("米粉")) return "/assets/Dishes/vermicelli.svg";
        if (n.EndsWith("汉堡") || n.EndsWith("汉堡包")) return "/assets/Dishes/burger.svg";
        if (n.EndsWith("粥")) return "/assets/Dishes/porridge.svg";
        if (n.EndsWith("面")) return "/assets/Dishes/noodles.svg";
        return "/assets/Dishes/cover.svg";
    }
}

public static class KindInfo
{
    public static string Office(Kind kind)
    {
        switch (kind)
        {
            case Kind.Meal: return "干饭审批处";
            case Kind.Focus: return "时间管理处";
            case Kind.Bill: return "财政管理处";
            case Kind.Rest: return "时间管理处";
            case Kind.Sleep: return "睡务管理处";
            default: return "猪事管理局";
        }
    }

    public static string Image(Kind kind, string category)
    {
        switch (kind)
        {
            case Kind.Meal: return "/assets/Departments/meal.svg";
            case Kind.Bill:
                if (category == "餐饮") return "/assets/Dishes/cover.svg";
                return "/assets/Departments/ledger.svg";
            case Kind.Sleep: return "/assets/Departments/moon.svg";
            case Kind.Rest: return "/assets/Departments/timer.svg";
            default: return "/assets/Departments/timer.svg";
        }
    }

    public static string Title(Kind kind)
    {
        switch (kind)
        {
            case Kind.Meal: return "选餐归档";
            case Kind.Focus: return "专注完成";
            case Kind.Bill: return "记入支出";
            case Kind.Rest: return "摸鱼结算";
            case Kind.Sleep: return "睡务登记";
            default: return "办理记录";
        }
    }
}

public sealed class MealApproval
{
    public string Dish { get; set; } = "";
    public int Reviews { get; set; }
    public DateTime Issued { get; set; }
    public bool Filed { get; set; }

    public void Draw(Club account, bool review, DateTime now)
    {
        bool reviewing = review && !Filed && Dish != "";
        string last = Dish;
        if (last == "")
        {
            for (int i = 0; i < account.Entries.Count; i++)
            {
                if (account.Entries[i].Type == Kind.Meal) { last = account.Entries[i].Title; break; }
            }
        }
        var pool = new List<string>();
        for (int i = 0; i < account.Menu.Count; i++)
        {
            string dish = account.Menu[i];
            if ((!account.AvoidRepeats && !reviewing) || dish != last) pool.Add(dish);
        }
        if (pool.Count == 0)
        {
            Dish = account.Menu.Count > 0 ? account.Menu[0] : "黄焖鸡米饭";
        }
        else
        {
            int index = (int)(DateTime.Now.Ticks % pool.Count);
            if (index < 0) index = -index;
            Dish = pool[index];
        }
        Reviews = reviewing ? Reviews + 1 : 0;
        Filed = false;
        Issued = now;
    }

    public Item? File(DateTime now)
    {
        if (Filed || Dish == "") return null;
        Filed = true;
        return new Item { Type = Kind.Meal, Title = Dish, When = now };
    }

    public string? AddDish(Club account, string value)
    {
        string title = value == null ? "" : value.Trim();
        if (title.Length < 1 || title.Length > 14) return "菜名需填写 1 至 14 个字。";
        if (account.Menu.Contains(title)) return "菜单里已经有这道菜了。";
        account.Menu.Add(title);
        return null;
    }

    public string? RemoveDish(Club account, string name)
    {
        if (account.Menu.Count <= 1) return "菜单至少保留一道菜。";
        if (!account.Menu.Remove(name)) return "菜单里找不到这道菜。";
        if (!Filed && Dish == name)
        {
            Dish = "";
            Reviews = 0;
        }
        return null;
    }
}

public sealed class PigBadge
{
    public string Title { get; set; } = "";
    public string Goal { get; set; } = "";
    public string ImagePath { get; set; } = "";
    public bool Unlocked { get; set; }
}

public sealed class PigProfile
{
    public const int FeedPrice = 3;
    public const int LevelSize = 80;
    public const int BadgeBonus = 5;
    public const string TMeal = "meal";
    public const string TFocus = "focus";
    public const string TBill = "bill";
    public const string TRest = "rest";
    public const string TPat = "pat";
    public const string TSleep = "sleep";

    public string Name { get; set; } = "小猪";
    public List<string> Stamps { get; set; } = new List<string>();
    public bool Imported { get; set; }
    public int FeedCount { get; set; }
    public int FoodAfterMeal { get; set; } = 55;
    public DateTime LastMeal { get; set; } = DateTime.Now;
    public bool ReactionTips { get; set; } = true;

    public static string StampKey(DateTime now, string task) => now.ToString("yyyy-MM-dd") + ":" + task;

    public bool DoneToday(string task, DateTime now) => Stamps.Contains(StampKey(now, task));

    public bool Has(string task)
    {
        for (int i = 0; i < Stamps.Count; i++)
        {
            string s = Stamps[i];
            int colon = s.IndexOf(':');
            if (colon >= 0 && s.Substring(colon + 1) == task) return true;
        }
        return false;
    }

    public static string TaskForKind(Kind kind)
    {
        switch (kind)
        {
            case Kind.Meal: return TMeal;
            case Kind.Focus: return TFocus;
            case Kind.Bill: return TBill;
            case Kind.Rest: return TRest;
            case Kind.Sleep: return TSleep;
            default: return TPat;
        }
    }

    public bool Credit(Kind kind, DateTime now) => CreditTask(TaskForKind(kind), now);

    public bool CreditTask(string task, DateTime now)
    {
        string key = StampKey(now, task);
        if (Stamps.Contains(key)) return false;
        Stamps.Add(key);
        return true;
    }

    public bool Pat(DateTime now) => CreditTask(TPat, now);

    public void ImportHistory(List<Item> entries)
    {
        if (Imported) return;
        for (int i = 0; i < entries.Count; i++) Credit(entries[i].Type, entries[i].When);
        Imported = true;
    }

    public static int CoinReward(string task)
    {
        if (task == TFocus) return 5;
        if (task == TMeal || task == TBill) return 3;
        if (task == TRest || task == TSleep) return 2;
        return 1;
    }

    public static int XpReward(string task)
    {
        if (task == TFocus) return 20;
        if (task == TMeal || task == TBill) return 10;
        if (task == TRest || task == TSleep) return 5;
        return 5;
    }

    public int Experience
    {
        get
        {
            int xp = 0;
            for (int i = 0; i < Stamps.Count; i++)
            {
                string s = Stamps[i];
                int colon = s.IndexOf(':');
                if (colon >= 0) xp += XpReward(s.Substring(colon + 1));
            }
            return xp + FeedCount * 5;
        }
    }

    public int Level => 1 + Experience / LevelSize;
    public int Affection => Math.Min(100, 20 + FeedCount * 4 + CountStamps(TPat) * 8);
    public int PatDays => CountStamps(TPat);

    private int CountStamps(string task)
    {
        int n = 0;
        for (int i = 0; i < Stamps.Count; i++)
        {
            string s = Stamps[i];
            int colon = s.IndexOf(':');
            if (colon >= 0 && s.Substring(colon + 1) == task) n++;
        }
        return n;
    }

    public string Rank
    {
        get
        {
            int level = Level;
            if (level == 1) return "实习办事员";
            if (level < 5) return "初级办事员";
            if (level < 10) return "业务骨干";
            if (level < 20) return "部门主管";
            return "猪事大管家";
        }
    }

    public List<PigBadge> Badges
    {
        get
        {
            var list = new List<PigBadge>();
            list.Add(new PigBadge { Title = "干饭先锋", Goal = "归档一次选餐", ImagePath = "/assets/Departments/meal.svg", Unlocked = Has(TMeal) });
            list.Add(new PigBadge { Title = "时间管理", Goal = "完成一次专注", ImagePath = "/assets/Departments/timer.svg", Unlocked = Has(TFocus) });
            list.Add(new PigBadge { Title = "账目清楚", Goal = "登记一笔支出", ImagePath = "/assets/Departments/ledger.svg", Unlocked = Has(TBill) });
            list.Add(new PigBadge { Title = "摸鱼专家", Goal = "结算一次摸鱼", ImagePath = "/assets/pet-fish.svg", Unlocked = Has(TRest) });
            list.Add(new PigBadge { Title = "饲养指导员", Goal = "累计喂食 3 次", ImagePath = "/assets/pet-apple.svg", Unlocked = FeedCount >= 3 });
            list.Add(new PigBadge { Title = "五级办事员", Goal = "等级达到 5 级", ImagePath = "/assets/pet-medal.svg", Unlocked = Level >= 5 });
            return list;
        }
    }

    public int Coins
    {
        get
        {
            int coins = 15;
            for (int i = 0; i < Stamps.Count; i++)
            {
                string s = Stamps[i];
                int colon = s.IndexOf(':');
                if (colon >= 0) coins += CoinReward(s.Substring(colon + 1));
            }
            var badges = Badges;
            int unlocked = 0;
            for (int i = 0; i < badges.Count; i++) if (badges[i].Unlocked) unlocked++;
            coins += BadgeBonus * unlocked;
            coins -= FeedCount * FeedPrice;
            return coins;
        }
    }

    public int Fullness(DateTime now)
    {
        int hours = (int)(now - LastMeal).TotalHours;
        if (hours < 0) hours = 0;
        int value = FoodAfterMeal - hours * 3;
        return value < 0 ? 0 : value;
    }

    public string? Feed(DateTime now)
    {
        int food = Fullness(now);
        if (food >= 100) return "已经吃得饱饱的啦，去办公吧。";
        if (Coins < FeedPrice) return "猪币不足，先办事赚点猪币。";
        FeedCount++;
        int next = food + 30;
        FoodAfterMeal = next > 100 ? 100 : next;
        LastMeal = now;
        return null;
    }
}

public sealed class SleepRequest
{
    public DateTime Started { get; set; }
    public bool Nap { get; set; }
    public int Minutes { get; set; }
    public bool Notified { get; set; }

    public DateTime Deadline => Started.AddMinutes(Minutes);
}

public sealed class SleepSchedule
{
    public bool Remind { get; set; } = true;
    public bool Notify { get; set; } = true;
    public int ReminderMinutes { get; set; } = 23 * 60;
    public bool HasNextReminder { get; set; }
    public DateTime NextReminder { get; set; }
    public int NapMinutes { get; set; } = 20;
    public SleepRequest? Pending { get; set; }

    public string ReminderText => FormatHm(ReminderMinutes);

    public static string FormatHm(int totalMinutes)
    {
        int h = totalMinutes / 60;
        int m = totalMinutes % 60;
        return Pad2(h) + ":" + Pad2(m);
    }

    public static string Pad2(int n) => n < 10 ? "0" + n : n.ToString();

    public void Plan(DateTime now)
    {
        if (!Remind)
        {
            HasNextReminder = false;
            return;
        }
        DateTime due = now.Date.AddMinutes(ReminderMinutes);
        HasNextReminder = true;
        NextReminder = due > now ? due : due.AddDays(1);
    }

    public void Start(DateTime now, bool nap, int minutes)
    {
        Pending = new SleepRequest { Started = now, Nap = nap, Minutes = nap ? minutes : 0, Notified = false };
        if (nap) NapMinutes = minutes;
        HasNextReminder = false;
    }

    public void Finish(DateTime now)
    {
        Pending = null;
        Plan(now);
    }

    // 0 = none, 1 = bedtime reminder due, 2 = nap finished, 3 = silent state change (needs save)
    public int Poll(DateTime now)
    {
        if (Pending != null)
        {
            SleepRequest req = Pending;
            if (!req.Nap || req.Notified || now < req.Started.AddMinutes(req.Minutes)) return 0;
            DateTime deadline = req.Started.AddMinutes(req.Minutes);
            req.Notified = true;
            if (now - deadline < TimeSpan.FromHours(1)) return 2;
            return 3;
        }
        if (!Remind) return 0;
        if (!HasNextReminder)
        {
            Plan(now);
            return 0;
        }
        if (NextReminder > now) return 0;
        DateTime due = NextReminder;
        Plan(now);
        if (now - due < TimeSpan.FromHours(1)) return 1;
        return 3;
    }
}

public static class SleepSlip
{
    public static string Span(long minutes)
    {
        if (minutes < 60) return minutes + " 分钟";
        if (minutes % 60 == 0) return (minutes / 60) + " 小时";
        return (minutes / 60) + " 小时 " + (minutes % 60) + " 分";
    }

    public static string TitleOf(Item item) => item.IsNap ? "午休" : "夜间睡眠";

    public static string Note(Item item)
    {
        DateTime start = item.When.AddMinutes(-item.Minutes);
        return start.ToString("M月d日 HH:mm") + " 入睡 · " + item.When.ToString("M月d日 HH:mm") + " 起床";
    }
}

public sealed class SleepValidation
{
    public int Field { get; set; } = -1;
    public string Error { get; set; } = "";
}

public static class SleepRules
{
    public static SleepValidation Validate(List<Item> entries, DateTime start, DateTime end, DateTime now, string editId)
    {
        var v = new SleepValidation();
        if (start.Year < 1900)
        {
            v.Field = 0;
            v.Error = "请填写 1900 年之后的入睡日期。";
            return v;
        }
        if (end <= start)
        {
            v.Field = 2;
            v.Error = "起床时间需要晚于入睡时间；跨夜请确认日期。";
            return v;
        }
        if (end > now)
        {
            v.Field = 3;
            v.Error = "起床时间不能晚于当前时间。";
            return v;
        }
        if (end - start > TimeSpan.FromDays(1))
        {
            v.Field = 0;
            v.Error = "单次睡眠最多 24 小时，请核对日期。";
            return v;
        }
        if (start.Second != 0 || start.Millisecond != 0 || end.Second != 0 || end.Millisecond != 0)
        {
            v.Field = 1;
            v.Error = "请填写精确到分钟的时间。";
            return v;
        }
        for (int i = 0; i < entries.Count; i++)
        {
            Item e = entries[i];
            if (e.Type != Kind.Sleep) continue;
            if (editId != "" && e.Id.ToString() == editId) continue;
            DateTime s = e.When.AddMinutes(-e.Minutes);
            DateTime eEnd = e.When;
            if (s < end && start < eEnd)
            {
                v.Field = 1;
                v.Error = "该时间段与已有睡眠记录重叠，请调整。";
                return v;
            }
        }
        return v;
    }
}

public sealed class LedgerInterval
{
    public DateTime Start { get; set; }
    public DateTime End { get; set; }
    public int Days => (End - Start).Days;
    public bool Contains(DateTime value) => value >= Start && value < End;

    public static LedgerInterval Of(Period period, DateTime value)
    {
        DateTime day = value.Date;
        DateTime start;
        DateTime end;
        if (period == Period.Week)
        {
            int dow = (int)day.DayOfWeek;
            int offset = (dow + 6) % 7;
            start = day.AddDays(-offset);
            end = start.AddDays(7);
        }
        else if (period == Period.Month)
        {
            start = new DateTime(day.Year, day.Month, 1);
            end = start.AddMonths(1);
        }
        else
        {
            start = new DateTime(day.Year, 1, 1);
            end = start.AddYears(1);
        }
        return new LedgerInterval { Start = start, End = end };
    }

    public static LedgerInterval Make(DateTime start, DateTime end) => new LedgerInterval { Start = start, End = end };
}

public sealed class Bucket
{
    public LedgerInterval Range { get; set; } = new LedgerInterval();
    public decimal Amount { get; set; }
    public int Count { get; set; }
}

public sealed class Slice
{
    public string Name { get; set; } = "";
    public int CategoryIndex { get; set; }
    public decimal Amount { get; set; }
}

public static class SpendingCategories
{
    public static readonly string[] All = new string[] { "餐饮", "购物", "交通", "娱乐", "其他" };

    public static int IndexOf(string category)
    {
        for (int i = 0; i < All.Length - 1; i++) if (All[i] == category) return i;
        return All.Length - 1;
    }
}

public sealed class Spending
{
    public Period Mode { get; set; }
    public DateTime Today { get; set; }
    public LedgerInterval Span { get; set; } = new LedgerInterval();
    public List<Item> Bills { get; set; } = new List<Item>();
    public decimal Total { get; set; }
    public decimal DailyAverage { get; set; }
    public decimal Previous { get; set; }
    public Bucket[] Bars { get; set; } = new Bucket[0];
    public Slice[] Slices { get; set; } = new Slice[0];
    public int Days { get; set; }
    public bool Current => Span.Contains(Today);

    public string Unit => Mode == Period.Week ? "周" : (Mode == Period.Month ? "月" : "年");

    public string Label
    {
        get
        {
            if (Mode == Period.Week)
            {
                DateTime last = Span.End.AddDays(-1);
                if (Span.Start.Year != last.Year)
                {
                    return Span.Start.ToString("yy/MM/dd") + " – " + last.ToString("yy/MM/dd");
                }
                return Span.Start.ToString("yyyy/MM/dd") + " – " + last.ToString("MM/dd");
            }
            if (Mode == Period.Month) return Span.Start.ToString("yyyy年 M月");
            return Span.Start.ToString("yyyy年");
        }
    }

    public Spending(List<Item> entries, Period period, DateTime anchor, DateTime today)
    {
        Today = today.Date;
        Mode = period;
        Span = LedgerInterval.Of(period, anchor);
        LedgerInterval previous = LedgerInterval.Of(period, Span.Start.AddDays(-1));
        Days = Current ? (Today - Span.Start).Days + 1 : Span.Days;
        if (Current)
        {
            if (period == Period.Year)
            {
                previous.End = Today.AddYears(-1).AddDays(1);
            }
            else
            {
                int limit = previous.Days < Days ? previous.Days : Days;
                previous.End = previous.Start.AddDays(limit);
            }
        }

        var categoryTotals = new decimal[SpendingCategories.All.Length];
        for (int i = 0; i < entries.Count; i++)
        {
            Item bill = entries[i];
            if (bill.Type != Kind.Bill || bill.When.Date > Today) continue;
            if (Span.Contains(bill.When))
            {
                Bills.Add(bill);
                int ci = SpendingCategories.IndexOf(bill.Category);
                categoryTotals[ci] += bill.Cost;
                Total += bill.Cost;
            }
            else if (previous.Contains(bill.When))
            {
                Previous += bill.Cost;
            }
        }
        DailyAverage = Days > 0 ? Total / Days : 0m;

        int barCount = period == Period.Year ? 12 : Span.Days;
        decimal[] barAmounts = new decimal[barCount];
        int[] barCounts = new int[barCount];
        for (int i = 0; i < Bills.Count; i++)
        {
            Item bill = Bills[i];
            int index = period == Period.Year ? bill.When.Month - 1 : (bill.When.Date - Span.Start).Days;
            if (index < 0 || index >= barCount) continue;
            barAmounts[index] += bill.Cost;
            barCounts[index] += 1;
        }
        var bars = new List<Bucket>();
        for (int i = 0; i < barCount; i++)
        {
            LedgerInterval range;
            if (period == Period.Year)
            {
                range = LedgerInterval.Make(Span.Start.AddMonths(i), Span.Start.AddMonths(i + 1));
            }
            else
            {
                range = LedgerInterval.Make(Span.Start.AddDays(i), Span.Start.AddDays(i + 1));
            }
            bars.Add(new Bucket { Range = range, Amount = barAmounts[i], Count = barCounts[i] });
        }
        Bars = bars.ToArray();

        var slices = new List<Slice>();
        for (int i = 0; i < SpendingCategories.All.Length; i++)
        {
            slices.Add(new Slice { Name = SpendingCategories.All[i], CategoryIndex = i, Amount = categoryTotals[i] });
        }
        for (int i = 0; i < slices.Count; i++)
        {
            for (int j = i + 1; j < slices.Count; j++)
            {
                if (slices[j].Amount > slices[i].Amount)
                {
                    Slice tmp = slices[i];
                    slices[i] = slices[j];
                    slices[j] = tmp;
                }
            }
        }
        Slices = slices.ToArray();
    }
}

public sealed class AnnualReport
{
    public int Year { get; set; }
    public int Days { get; set; }
    public int LongestStreak { get; set; }
    public int Meals { get; set; }
    public string Favorite { get; set; } = "";
    public int FavoriteCount { get; set; }
    public int FocusCount { get; set; }
    public long FocusMinutes { get; set; }
    public long BestFocusDay { get; set; }
    public int BillCount { get; set; }
    public decimal SpendingTotal { get; set; }
    public string MainCategory { get; set; } = "";
    public long RestSeconds { get; set; }
    public decimal Estimate { get; set; }
    public int RestCount { get; set; }
    public int SleepCount { get; set; }
    public int Nights { get; set; }
    public long NightMinutes { get; set; }
    public int NapCount { get; set; }
    public long NapMinutes { get; set; }
    public int MeanNightMinutes => Nights == 0 ? 0 : (int)Math.Round((double)NightMinutes / Nights);
    public int Count => Meals + FocusCount + BillCount + RestCount + SleepCount;

    public string Title
    {
        get
        {
            if (Count == 0) return "充实的空白年";
            if (Nights >= 100) return "年度睡务标兵";
            if (Meals >= 3 && FavoriteCount * 2 >= Meals) return "专一干饭模范";
            if (FocusMinutes >= 120 && FocusMinutes * 60 >= RestSeconds) return "时间管理小能手";
            if (RestSeconds >= 3600) return "带薪休息研究员";
            if (BillCount >= 10) return "账目清楚小管家";
            if (Meals > 0) return "干饭办事员";
            if (Nights > 0) return "睡务管理处常客";
            if (NapCount > 0) return "午休爱好者";
            return "猪事初办";
        }
    }

    public AnnualReport(List<Item> entries, int year)
    {
        Year = year;
        var records = new List<Item>();
        for (int i = 0; i < entries.Count; i++) if (entries[i].When.Year == year) records.Add(entries[i]);

        var days = new List<string>();
        for (int i = 0; i < records.Count; i++)
        {
            string key = records[i].When.ToString("yyyy-MM-dd");
            if (!days.Contains(key)) days.Add(key);
        }
        days.Sort();
        Days = days.Count;
        int streak = 0;
        DateTime lastDay = DateTime.MinValue;
        for (int i = 0; i < days.Count; i++)
        {
            DateTime day = DateTime.Parse(days[i]);
            if (i > 0 && (day - lastDay).Days == 1) streak++;
            else streak = 1;
            if (streak > LongestStreak) LongestStreak = streak;
            lastDay = day;
        }

        var mealCounts = new Dictionary<string, int>();
        for (int i = 0; i < records.Count; i++)
        {
            Item e = records[i];
            if (e.Type == Kind.Meal)
            {
                Meals++;
                mealCounts[e.Title] = mealCounts.ContainsKey(e.Title) ? mealCounts[e.Title] + 1 : 1;
            }
            else if (e.Type == Kind.Focus)
            {
                FocusCount++;
                FocusMinutes += e.Minutes;
                string dayKey = e.When.ToString("yyyy-MM-dd");
                focusDayTotals[dayKey] = focusDayTotals.ContainsKey(dayKey) ? focusDayTotals[dayKey] + e.Minutes : e.Minutes;
            }
            else if (e.Type == Kind.Bill)
            {
                BillCount++;
                SpendingTotal += e.Cost;
                categoryTotals[e.Category] = categoryTotals.ContainsKey(e.Category) ? categoryTotals[e.Category] + e.Cost : e.Cost;
            }
            else if (e.Type == Kind.Rest)
            {
                RestCount++;
                RestSeconds += e.Seconds;
                Estimate += e.EstimatedPay;
            }
            else if (e.Type == Kind.Sleep)
            {
                SleepCount++;
                if (e.IsNap)
                {
                    NapCount++;
                    NapMinutes += e.Minutes;
                }
                else
                {
                    string nightKey = e.When.ToString("yyyy-MM-dd");
                    nightTotals[nightKey] = nightTotals.ContainsKey(nightKey) ? nightTotals[nightKey] + e.Minutes : e.Minutes;
                }
            }
        }

        foreach (KeyValuePair<string, int> pair in mealCounts)
        {
            if (pair.Value > FavoriteCount)
            {
                Favorite = pair.Key;
                FavoriteCount = pair.Value;
            }
        }
        foreach (KeyValuePair<string, int> pair in focusDayTotals)
        {
            if (pair.Value > BestFocusDay) BestFocusDay = pair.Value;
        }
        decimal bestCategory = -1m;
        var categories = SpendingCategories.All;
        for (int i = 0; i < categories.Length; i++)
        {
            string name = categories[i];
            if (categoryTotals.ContainsKey(name))
            {
                decimal amount = categoryTotals[name];
                if (amount > bestCategory)
                {
                    bestCategory = amount;
                    MainCategory = name;
                }
            }
        }
        Nights = nightTotals.Count;
        foreach (KeyValuePair<string, long> pair in nightTotals) NightMinutes += pair.Value;
    }

    private readonly Dictionary<string, int> focusDayTotals = new Dictionary<string, int>();
    private readonly Dictionary<string, long> nightTotals = new Dictionary<string, long>();
    private readonly Dictionary<string, decimal> categoryTotals = new Dictionary<string, decimal>();
}

public sealed class Club
{
    public string Name { get; set; } = "小猪同学";
    public DateTime Joined { get; set; } = DateTime.Today;
    public string Number { get; set; } = "";
    public List<string> Menu { get; set; } = new List<string>();
    public List<Item> Entries { get; set; } = new List<Item>();
    public SleepSchedule Sleep { get; set; } = new SleepSchedule();
    public PigProfile Pig { get; set; } = new PigProfile();
    public decimal HourlyRate { get; set; }
    public int Minutes { get; set; } = 25;
    public bool AvoidRepeats { get; set; } = true;
    public bool HideHallAmounts { get; set; }
    public bool NotifyFocus { get; set; } = true;
    public bool ReduceMotion { get; set; }
    public bool DarkMode { get; set; }
    public TimerState? ActiveTimer { get; set; }

    public decimal TodayCost
    {
        get
        {
            DateTime today = DateTime.Today;
            decimal total = 0m;
            for (int i = 0; i < Entries.Count; i++)
            {
                Item e = Entries[i];
                if (e.Type == Kind.Bill && e.When.Date == today) total += e.Cost;
            }
            return total;
        }
    }

    public int TodayMinutes
    {
        get
        {
            DateTime today = DateTime.Today;
            int total = 0;
            for (int i = 0; i < Entries.Count; i++)
            {
                Item e = Entries[i];
                if (e.Type == Kind.Focus && e.When.Date == today) total += e.Minutes;
            }
            return total;
        }
    }

    public static Club CreateDefault()
    {
        var c = new Club();
        c.Number = "FZ-" + CreateMemberNumber();
        c.Menu.Add("黄焖鸡米饭");
        c.Menu.Add("番茄牛腩面");
        c.Menu.Add("鲜肉小馄饨");
        c.Menu.Add("海南鸡饭");
        c.Menu.Add("砂锅米线");
        c.Menu.Add("牛肉汉堡");
        c.Menu.Add("三鲜水饺");
        c.Menu.Add("咖喱鸡排饭");
        c.Menu.Add("麻辣烫");
        c.Menu.Add("照烧鸡腿饭");
        c.Menu.Add("兰州拉面");
        c.Menu.Add("香菇滑鸡粥");
        c.Pig.LastMeal = DateTime.Now;
        c.Sleep.Plan(DateTime.Now);
        return c;
    }

    private static string CreateMemberNumber()
    {
        long ticks = DateTime.Now.Ticks;
        int value = (int)(ticks % 900000) + 100000;
        return value.ToString();
    }
}

public sealed class TimerState
{
    public bool Rest { get; set; }
    public string Task { get; set; } = "";
    public bool Paused { get; set; }
    public int SpentSeconds { get; set; }
    public int Minutes { get; set; }
    public decimal Rate { get; set; }
    public DateTime SavedAt { get; set; }
}
