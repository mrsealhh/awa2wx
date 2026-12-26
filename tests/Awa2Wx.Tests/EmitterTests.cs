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

    [Fact]
    public void Emits_textarea_as_a_leaf_with_value_and_events()
    {
        var (wxml, stats) = Emit("""
            <div>
              <textarea id="note" value="@note" auto-height="true" maxlength="120" @oninput="Edit" @onlinechange="Resize" />
              <text>After textarea</text>
              <textarea focus="@focused"></textarea>
            </div>
            """);
        Assert.Contains("<textarea id=\"note\" value=\"{{note}}\" auto-height=\"true\" maxlength=\"120\" bindinput=\"Edit\" bindlinechange=\"Resize\" />", wxml);
        Assert.Contains("<text>After textarea</text>", wxml);
        Assert.Contains("<textarea focus=\"{{focused}}\" />", wxml);
        Assert.Equal(2, stats.Events);
    }

    [Fact]
    public void Emits_label_with_nested_control()
    {
        var (wxml, _) = Emit("""
            <label for="note"><text>Note</text><textarea id="note" /></label>
            """);
        Assert.Contains("<label for=\"note\">", wxml);
        Assert.Contains("<text>Note</text>", wxml);
        Assert.Contains("<textarea id=\"note\" />", wxml);
        Assert.Contains("</label>", wxml);
    }

    [Fact]
    public void Emits_swiper_items_preserving_children_and_events()
    {
        var (wxml, stats) = Emit("""
            <swiper current="@selected" indicator-dots="true" autoplay="false" circular="true" interval="3000" @onchange="Slide" @onanimationfinish="Finished">
              @foreach (var slide in slides) {
                <swiper-item @key="slide.id" item-id="@slide.id"><text>@slide.title</text></swiper-item>
              }
            </swiper>
            """);
        Assert.Contains("<swiper current=\"{{selected}}\" indicator-dots=\"true\" autoplay=\"false\" circular=\"true\" interval=\"3000\" bindchange=\"Slide\" bindanimationfinish=\"Finished\">", wxml);
        Assert.Contains("wx:for=\"{{slides}}\"", wxml);
        Assert.Contains("wx:key=\"id\"", wxml);
        Assert.Contains("<swiper-item item-id=\"{{slide.id}}\">", wxml);
        Assert.Contains("<text>{{slide.title}}</text>", wxml);
        Assert.Contains("</swiper-item>", wxml);
        Assert.Equal(2, stats.Events);
    }

    [Fact]
    public void Emits_picker_modes_and_child_trigger()
    {
        var (wxml, stats) = Emit("""
            <picker mode="selector" range="@options" range-key="name" value="@choice" @onchange="Pick" @oncancel="Cancel"><button>Select</button></picker>
            <picker mode="date" start="2026-01-01" end="2026-12-31" fields="day"><text>Date</text></picker>
            """);
        Assert.Contains("<picker mode=\"selector\" range=\"{{options}}\" range-key=\"name\" value=\"{{choice}}\" bindchange=\"Pick\" bindcancel=\"Cancel\">", wxml);
        Assert.Contains("<button>Select</button>", wxml);
        Assert.Contains("<picker mode=\"date\" start=\"2026-01-01\" end=\"2026-12-31\" fields=\"day\">", wxml);
        Assert.Contains("<text>Date</text>", wxml);
        Assert.Equal(2, stats.Events);
    }

    [Theory]
    [InlineData("textarea")]
    [InlineData("label")]
    [InlineData("swiper")]
    [InlineData("swiper-item")]
    [InlineData("picker")]
    public void Recognizes_new_tags_as_builtin(string tag)
    {
        Assert.True(WxmlEmitter.IsBuiltinTag(tag));
    }

    [Theory]
    [InlineData("<textarea>unexpected child</textarea>", "child")]
    [InlineData("<textarea unknown=\"x\" />", "Unsupported attribute")]
    [InlineData("<swiper range=\"x\"></swiper>", "Unsupported attribute")]
    [InlineData("<picker @onwheel=\"Handler\"></picker>", "Unsupported event")]
    public void Rejects_unsupported_native_container_markup(string markup, string expected)
    {
        var ex = Assert.Throws<CompileException>(() => Emit(markup));
        Assert.Contains(expected, ex.Message, StringComparison.OrdinalIgnoreCase);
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
