using System;
using System.Collections.Generic;
using System.Linq;
using Awa2Wx.Core;
using Xunit;

namespace Awa2Wx.Tests;

public sealed class EmitterTests
{
    private static (string Wxml, CompileStats Stats) Emit(string markup)
    {
        var stats = new CompileStats();
        var warnings = new List<string>();
        string wxml = new WxmlEmitter(stats, warnings).Emit(AwauiParser.Parse(markup));
        return (wxml, stats);
    }

    [Fact]
    public void Lowers_tags_attributes_and_interpolations()
    {
        var (wxml, stats) = Emit("""
            <div class="@(dark ? 'root dark' : 'root')">
              <span class="label">Hi @name</span>
              <input class="search" value="@query" @oninput="OnInput" />
            </div>
            """);
        Assert.Contains("<view class=\"{{dark ? 'root dark' : 'root'}}\">", wxml);
        Assert.Contains("<text class=\"label\">Hi {{name}}</text>", wxml);
        Assert.Contains("<input class=\"search\" value=\"{{query}}\" bindinput=\"OnInput\" />", wxml);
        Assert.Contains("root", stats.UsedClasses);
        Assert.Contains("dark", stats.UsedClasses);
        Assert.Equal(1, stats.Events);
    }

    [Fact]
    public void Lowers_empty_or_container_spans_to_view_but_leaf_spans_to_text()
    {
        var (wxml, _) = Emit("""
            <div>
              <span class="dot"></span>
              <span class="chip"><AppIcon Name="star" Class="ic" /><text>Star</text></span>
              <span class="plain">text only</span>
            </div>
            """);
        Assert.Contains("<view class=\"dot\"></view>", wxml);
        Assert.Contains("<view class=\"chip\">", wxml);
        Assert.Contains("<view class=\"app-icon ai ai-star ic\"></view>", wxml);
        Assert.Contains("<text>Star</text>", wxml);
        Assert.Contains("<text class=\"plain\">text only</text>", wxml);
    }

    [Fact]
    public void Lowers_app_icon_with_dynamic_name()
    {
        var (wxml, stats) = Emit("""<AppIcon Name="@(dark ? 'sun' : 'moon')" Class="ic theme" />""");
        Assert.Contains("class=\"app-icon ai ai-{{dark ? 'sun' : 'moon'}} ic theme\"", wxml);
        Assert.Equal(1, stats.AppIcons);
    }

    [Fact]
    public void Compiles_event_calls_with_arguments_to_dataset_and_dispatcher()
    {
        var (wxml, stats) = Emit("""
            @foreach (var s in samples)
            {
              <div @key="s.id" @onclick="Select(s.id, s.name)">@s.name</div>
            }
            """);
        Assert.Contains("wx:for=\"{{samples}}\"", wxml);
        Assert.Contains("wx:for-item=\"s\"", wxml);
        Assert.Contains("wx:key=\"id\"", wxml);
        Assert.Contains("bindtap=\"__event\" data-evt=\"Select\" data-arg0=\"{{s.id}}\" data-arg1=\"{{s.name}}\"", wxml);
        Assert.Contains("Select(via __event)", stats.EventHandlers);
    }

    [Fact]
    public void Compiles_if_else_chain_to_block_directives()
    {
        var (wxml, stats) = Emit("""
            @if (tab == 'a') { <text>A</text> }
            else if (tab == 'b') { <text>B</text> }
            else { <text>C</text> }
            """);
        Assert.Contains("<block wx:if=\"{{tab == 'a'}}\">", wxml);
        Assert.Contains("<block wx:elif=\"{{tab == 'b'}}\">", wxml);
        Assert.Contains("<block wx:else>", wxml);
        Assert.Equal(1, stats.IfBlocks);
    }

    [Theory]
    [InlineData("<div class=\"@(Store.Data.Value.Name)\"></div>", "Store.")]
    [InlineData("<div @onclick=\"() => Tap()\"></div>", "event expression")]
    [InlineData("<div data@x></div>", "attribute")]
    [InlineData("<section></section>", "Unsupported element")]
    public void Rejects_unsupported_markup_clearly(string markup, string expected)
    {
        var ex = Assert.Throws<CompileException>(() => Emit(markup));
        Assert.Contains(expected, ex.Message, StringComparison.OrdinalIgnoreCase);
    }
}
