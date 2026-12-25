using System.Collections.Generic;
using System.Linq;
using Awa2Wx.Core;
using Awa2Wx.Core.CSharp;
using Xunit;

namespace Awa2Wx.Tests;

public sealed class MarkupCSharpSynthesizerTests
{
    [Fact]
    public void Synthesizes_code_source_with_line_mapping_and_state_wrappers()
    {
        const string markup = """
            @namespace Demo.Components
            @using System.Globalization
            <div>@Picker</div>

            @code {
                [State] string _picker = string.Empty;
                [State] int _profileLimit = 15;
                public string Display => _picker;
            }
            """;
        AwauiDocument doc = AwauiParser.ParseDocument(markup);
        IReadOnlyList<CSharpSourceFile> sources = MarkupCSharpSynthesizer.Synthesize(
            doc, "Demo.Pages.FilterBar", "components/FilterBar.awaui", new[] { "Demo.Shared" });

        Assert.Equal(2, sources.Count);
        string code = sources[0].Text;
        Assert.Contains("namespace Demo.Components;", code);
        Assert.Contains("public partial class FilterBar : AwAUI.UI.Component", code);
        Assert.Contains("using System.Globalization;", code);
        Assert.Contains("using Demo.Shared;", code);
        Assert.Contains("using AwAUI;", code);
        Assert.Contains("#line 5 \"components/FilterBar.awaui\"", code);
        Assert.Contains("[State] string _picker = string.Empty;", code);

        string state = sources[1].Text;
        Assert.Contains("public string Picker", state);
        Assert.Contains("get => _picker;", state);
        Assert.Contains("set => _picker = value;", state);
        Assert.Contains("public int ProfileLimit", state);
        Assert.DoesNotContain("Display", state);
    }

    [Fact]
    public void Returns_no_sources_when_markup_has_no_code_blocks()
    {
        AwauiDocument doc = AwauiParser.ParseDocument("<div>@Name</div>");
        IReadOnlyList<CSharpSourceFile> sources = MarkupCSharpSynthesizer.Synthesize(doc, "Demo.Page", "pages/Page.awaui");
        Assert.Empty(sources);
    }

    [Fact]
    public void Rejects_state_fields_without_leading_underscore()
    {
        const string markup = """
            <div></div>
            @code {
                [State] bool ready;
            }
            """;
        AwauiDocument doc = AwauiParser.ParseDocument(markup);
        var ex = Assert.Throws<CompileException>(() => MarkupCSharpSynthesizer.Synthesize(doc, "Demo.Page", "pages/Page.awaui"));
        Assert.Contains("[State]", ex.Message);
        Assert.Contains("ready", ex.Message);
    }

    [Fact]
    public void Uses_component_namespace_when_markup_has_no_namespace_directive()
    {
        const string markup = """
            <div></div>
            @code {
                public string Label => "x";
            }
            """;
        AwauiDocument doc = AwauiParser.ParseDocument(markup);
        IReadOnlyList<CSharpSourceFile> sources = MarkupCSharpSynthesizer.Synthesize(doc, "HelloMini.HelloPage", "pages/Hello.awaui");
        string code = sources.Single().Text;
        Assert.Contains("namespace HelloMini;", code);
        Assert.Contains("public partial class HelloPage", code);
    }
}
