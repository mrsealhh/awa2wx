using System.Collections.Generic;

namespace ChartMini;

public sealed class ChartPage
{
    public ChartPayload BarData { get; } = new ChartPayload
    {
        Kind = "bar",
        Categories = new List<string> { "1月", "2月", "3月", "4月", "5月" },
        Series = new List<ChartSeriesView>
        {
            new ChartSeriesView("订单", "#d97706", new List<double> { 12.0, 18.0, 15.0, 24.0, 30.0 }),
            new ChartSeriesView("复购", "#0f766e", new List<double> { 4.0, 6.0, 7.0, 9.0, 14.0 }),
        },
    };

    public ChartPayload LineData { get; } = new ChartPayload
    {
        Kind = "line",
        Categories = new List<string> { "W1", "W2", "W3", "W4", "W5", "W6" },
        Series = new List<ChartSeriesView>
        {
            new ChartSeriesView("转化率", "#2563eb", new List<double> { 2.4, 3.1, 2.8, 3.9, 4.4, 4.1 }),
            new ChartSeriesView("目标", "#be123c", new List<double> { 3.0, 3.0, 3.5, 3.5, 4.0, 4.5 }),
        },
    };

    public ChartPayload PieData { get; } = new ChartPayload
    {
        Kind = "pie",
        Labels = new List<string> { "小程序", "App", "网页", "其他" },
        Values = new List<double> { 46.0, 28.0, 18.0, 8.0 },
    };

    public string LastTap { get; private set; } = "点击柱状图查看数据提示";

    public string Summary => "3 张图表 · 共享 Canvas 2D 渲染器";

    public void OnTap()
    {
        LastTap = "已点选图表（原生 Canvas 2D 命中测试）";
    }
}
