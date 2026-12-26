using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Awa2Wx.Core.CSharp;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Awa2Wx.Core.Templates;

internal sealed class TemplateLoweringResult
{
    public List<MarkupNode> Nodes { get; init; } = new();
    public string? GeneratedSource { get; init; }
    public int ExpressionCount { get; init; }
    public int LoopCount { get; init; }
    public int EventCount { get; init; }
}

/// <summary>
/// Lowers real C# template expressions, loop item wrappers, statement blocks and lambda events
/// in an <c>.awaui</c> document into generated C# partial-class members plus WXML-safe expressions.
/// Unsupported constructs fail with a <see cref="CompileException"/> that points at the markup line.
/// </summary>
internal static class TemplateLowering
{
    private static readonly SymbolDisplayFormat TypeFormat = new(
        globalNamespaceStyle: SymbolDisplayGlobalNamespaceStyle.Included,
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces,
        genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters,
        miscellaneousOptions: SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers | SymbolDisplayMiscellaneousOptions.UseSpecialTypes);

    private static readonly Regex SimpleIdentifierRegex = new(@"^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.Compiled);

    private static bool IsChartTag(string tag) => tag is "Chart" or "PieChart" or "LineChart" or "BarChart";

    private static readonly HashSet<string> InputLikeEvents = new(StringComparer.Ordinal)
    {
        "input", "change", "confirm", "blur", "focus",
    };

    public static TemplateLoweringResult Lower(
        AwauiDocument document,
        string componentFullName,
        string markupRelativePath,
        IReadOnlyList<CSharpSourceFile> baseSources,
        IEnumerable<string>? projectUsings = null,
        IReadOnlyDictionary<string, HashSet<string>>? liveComponentProps = null)
    {
        var lowerer = new PageLowerer(document, componentFullName, markupRelativePath, baseSources, projectUsings, liveComponentProps);
        return lowerer.Run();
    }

    internal static string TypeDisplay(ITypeSymbol type)
    {
        return type.ToDisplayString(TypeFormat);
    }

    private sealed class PageLowerer
    {
        private readonly AwauiDocument _document;
        private readonly string _componentFullName;
        private readonly string _markupPath;
        private readonly string _pathDisplay;
        private readonly string _ns;
        private readonly string _className;
        private readonly List<string> _usings;
        private readonly IReadOnlyList<CSharpSourceFile> _baseSources;
        private readonly IReadOnlyDictionary<string, HashSet<string>>? _liveComponentProps;

        private readonly List<TemplateExpr> _exprs = new();
        private readonly List<LoopScope> _loops = new();
        private readonly List<BinderPlan> _binders = new();
        private readonly List<EventPlan> _events = new();
        private readonly List<BlockPlan> _blocks = new();
        private readonly List<MarkupNode> _loweredNodes = new();
        private readonly StringBuilder _probeMain = new();
        private List<GuardTerm> _activeGuards = new();

        private int _nextId;
        private int _processedEventCount;
        private int _probeMainSourceOffset;
        private Dictionary<string, string> _replacements = new(StringComparer.Ordinal);

        public PageLowerer(
            AwauiDocument document,
            string componentFullName,
            string markupRelativePath,
            IReadOnlyList<CSharpSourceFile> baseSources,
            IEnumerable<string>? projectUsings,
            IReadOnlyDictionary<string, HashSet<string>>? liveComponentProps = null)
        {
            _document = document;
            _componentFullName = componentFullName.Trim();
            var resolved = MarkupCSharpSynthesizer.ResolveComponent(document, componentFullName, markupRelativePath);
            _ns = resolved.Namespace;
            _className = resolved.ClassName;
            _markupPath = resolved.NormalizedPath;
            _pathDisplay = _markupPath;
            _usings = MarkupCSharpSynthesizer.BuildUsings(document, projectUsings);
            _baseSources = baseSources;
            _liveComponentProps = liveComponentProps;
        }

        public TemplateLoweringResult Run()
        {
            var rootScope = new LexicalScope(null);
            WalkNodes(_document.Nodes, loop: null, rootScope, _loweredNodes);
            ResolveAll();
            List<MarkupNode> finalNodes = ResolveNodes(_loweredNodes);
            string? generated = BuildGeneratedSource();
            return new TemplateLoweringResult
            {
                Nodes = finalNodes,
                GeneratedSource = generated,
                ExpressionCount = _exprs.Count(e => !e.SkipProbe),
                LoopCount = _loops.Count,
                EventCount = _processedEventCount,
            };
        }

        // ------------------------------------------------------------ phase 1: walk and build probe

        private void WalkNodes(List<MarkupNode> nodes, LoopScope? loop, LexicalScope scope, List<MarkupNode> output)
        {
            LexicalScope listScope = scope.Child();
            foreach (MarkupNode node in nodes)
            {
                output.Add(WalkNode(node, loop, listScope));
            }
        }

        private MarkupNode WalkNode(MarkupNode node, LoopScope? loop, LexicalScope scope)
        {
            switch (node)
            {
                case MarkupText text:
                    return new MarkupText(RewriteRaw(text.Raw, text.Line, loop, scope), text.Line);
                case MarkupStatementBlock statementBlock:
                    RegisterStatementBlock(statementBlock, loop, scope);
                    return statementBlock;
                case MarkupElement element:
                {
                    var attrs = new List<MarkupAttr>();
                    foreach (MarkupAttr attr in element.Attrs)
                    {
                        if (element.Tag == "slot")
                        {
                            // Slot names/attributes are static WXML; validated by WxmlEmitter (do not treat as template expressions).
                            attrs.Add(attr);
                            continue;
                        }
                        if (IsChartTag(element.Tag) && attr.Name.StartsWith("@", StringComparison.Ordinal))
                        {
                            if (attr.Name != "@ontap")
                            {
                                string supported = element.Tag switch
                                {
                                    "Chart" => "Data, Height, Kind, ShowLegend, @ontap",
                                    "PieChart" => "Slices, Width, Height, InnerRadiusRatio, ShowSliceLabels, ShowLegend, Padding, UsePortalTooltip, @ontap",
                                    "LineChart" => "Series, XLabels, Width, Height, Smooth, ShowGridLines, ShowCrosshair, UsePortalTooltip, ShowLegend, MaxRenderPoints, Padding, @ontap",
                                    _ => "Series, Categories, Width, Height, ShowGridLines, ShowValueLabels, UsePortalTooltip, CornerRadius, ShowLegend, Padding, @ontap",
                                };
                                throw Error(element.Line, $"Unsupported {element.Tag} attribute '{attr.Name}'. Supported: {supported}.");
                            }
                            if (!SimpleIdentifierRegex.IsMatch(attr.Value.Trim()))
                            {
                                throw Error(element.Line, $"Unsupported event expression '@ontap=\"{attr.Value}\"'. <{element.Tag}> @ontap supports a method name only; move arguments or lambdas into a component method.");
                            }
                        }
                        if (attr.Name == "@key")
                        {
                            if (loop != null)
                            {
                                string rawKey = attr.Value.Trim();
                                TemplateExpr keyExpr = CreateExpr(rawKey, element.Line, loop, ExprKind.LoopKey, scope);
                                attrs.Add(new MarkupAttr(attr.Name, keyExpr.Marker, attr.HasValue));
                            }
                            else
                            {
                                attrs.Add(attr);
                            }
                            continue;
                        }
                        if (attr.Name.StartsWith("@on", StringComparison.Ordinal))
                        {
                            string newHandler = ProcessEvent(attr, element.Line, loop, scope);
                            attrs.Add(new MarkupAttr(attr.Name, newHandler, attr.HasValue));
                            continue;
                        }
                        if (!attr.HasValue)
                        {
                            attrs.Add(attr);
                            continue;
                        }
                        // Live object props bound to a simple owner path (Store, @Store, @(Store.Sub))
                        // are passed as a runtime token so the child resolves the real C# instance
                        // from its owner instead of receiving a JSON copy through WXML data.
                        if (_liveComponentProps != null
                            && _liveComponentProps.TryGetValue(element.Tag, out HashSet<string>? liveProps)
                            && liveProps.Contains(attr.Name)
                            && ComponentNaming.TryExtractLivePath(attr.Value, out string livePath))
                        {
                            attrs.Add(new MarkupAttr(attr.Name, ComponentNaming.LiveTokenPrefix + livePath, true));
                            continue;
                        }
                        string value = RewriteRaw(attr.Value, element.Line, loop, scope);
                        attrs.Add(new MarkupAttr(attr.Name, value, true));
                    }
                    var children = new List<MarkupNode>();
                    if (element.Children.Count > 0)
                    {
                        _probeMain.Append("{\n");
                        WalkNodes(element.Children, loop, scope, children);
                        _probeMain.Append("}\n");
                    }
                    return new MarkupElement(element.Tag, attrs, children, element.Line);
                }
                case MarkupIf ifNode:
                    return WalkIf(ifNode, loop, scope);
                case MarkupForEach forEach:
                    return WalkForEach(forEach, loop, scope);
                case MarkupFor forNode:
                    return WalkFor(forNode, loop, scope);
                case MarkupWhile whileNode:
                    return WalkWhile(whileNode, loop, scope);
                case MarkupSwitch switchNode:
                    return WalkSwitch(switchNode, loop, scope);
                default:
                    throw new CompileException($"Unsupported node type {node.GetType().Name} in C# template mode ({_pathDisplay}).");
            }
        }

        private MarkupNode WalkIf(MarkupIf ifNode, LoopScope? loop, LexicalScope scope)
        {
            var branches = new List<MarkupBranch>();
            var priorConditions = new List<TemplateExpr>();
            for (int i = 0; i < ifNode.Branches.Count; i++)
            {
                MarkupBranch branch = ifNode.Branches[i];
                LexicalScope branchScope = scope.Child();
                ConditionPlan? condition = null;
                if (branch.Condition != null)
                {
                    condition = PrepareCondition(branch.Condition, branch.Line, scope, loop);
                }

                if (i == 0)
                {
                    AppendLineDirective(_probeMain, branch.Line);
                    _probeMain.Append("if (");
                }
                else if (condition != null)
                {
                    AppendLineDirective(_probeMain, branch.Line);
                    _probeMain.Append("else if (");
                }
                else
                {
                    _probeMain.Append("else");
                }

                if (condition != null)
                {
                    condition.Expr.ProbeOffset = _probeMain.Length;
                    _probeMain.Append(condition.Expr.ProbeRaw).Append(")\n{\n");
                    foreach (BinderPlan binder in condition.Binders)
                    {
                        _probeMain.Append("var ").Append(binder.ProbeVar).Append(" = ").Append(binder.Name).Append(";\n");
                        branchScope.BindBinder(binder);
                    }
                    _probeMain.AppendLine("#line hidden");
                }
                else
                {
                    _probeMain.Append("\n{\n");
                }

                var branchGuards = new List<GuardTerm>(_activeGuards);
                foreach (TemplateExpr prior in priorConditions)
                {
                    branchGuards.Add(new GuardTerm(prior, false));
                }
                if (condition != null)
                {
                    branchGuards.Add(new GuardTerm(condition.Expr, true));
                    priorConditions.Add(condition.Expr);
                }

                List<GuardTerm> savedGuards = _activeGuards;
                _activeGuards = branchGuards;
                var children = new List<MarkupNode>();
                WalkNodes(branch.Children, loop, branchScope, children);
                _activeGuards = savedGuards;
                _probeMain.Append("}\n");
                branches.Add(new MarkupBranch(condition?.Expr.Marker, children, branch.Line));
            }
            return new MarkupIf(branches, ifNode.Line);
        }

        private MarkupNode WalkForEach(MarkupForEach forEach, LoopScope? loop, LexicalScope scope)
        {
            if (loop != null)
            {
                for (LoopScope? ancestor = loop; ancestor != null; ancestor = ancestor.Parent)
                {
                    if (ancestor.Kind != LoopKind.While && string.Equals(ancestor.VarName, forEach.VarName, StringComparison.Ordinal))
                    {
                        throw Error(forEach.Line, $"Nested @foreach iteration variable '{forEach.VarName}' conflicts with an enclosing loop variable in C# template mode. Use a distinct variable name.");
                    }
                }
            }
            int loopId = _loops.Count;
            string collectionRaw = forEach.CollectionExpr.Trim();
            string collectionEmit = RewriteScopeIdentifiers(collectionRaw, scope, sourceLoop: null, forEach.Line);
            var scopeLoop = new LoopScope
            {
                Id = loopId,
                Kind = LoopKind.ForEach,
                Parent = loop,
                VarName = forEach.VarName,
                Line = forEach.Line,
                CollectionProbeRaw = collectionRaw,
                CollectionEmitRaw = collectionEmit,
                CollectionProbeVar = $"__col{loopId}",
                LoopVarProbeVar = $"__lv{loopId}",
            };
            _loops.Add(scopeLoop);
            loop?.Children.Add(scopeLoop);

            _probeMain.Append("{\n");
            AppendLineDirective(_probeMain, forEach.Line);
            _probeMain.Append("var ").Append(scopeLoop.CollectionProbeVar).Append(" = ").Append(collectionRaw).AppendLine(";");
            _probeMain.AppendLine("#line hidden");
            _probeMain.Append("foreach (var ").Append(forEach.VarName).Append(" in ").Append(scopeLoop.CollectionProbeVar).AppendLine(")");
            _probeMain.AppendLine("{");
            _probeMain.Append("var ").Append(scopeLoop.LoopVarProbeVar).Append(" = ").Append(forEach.VarName).AppendLine(";");
            LexicalScope loopScope = scope.Child();
            loopScope.BindLoopVariable(forEach.VarName, scopeLoop);
            var children = new List<MarkupNode>();
            WalkNodes(forEach.Children, scopeLoop, loopScope, children);
            _probeMain.Append("}\n}\n");
            return new MarkupForEach(forEach.VarName, scopeLoop.WxmlCollectionExpr, children, forEach.Line);
        }

        private MarkupNode WalkFor(MarkupFor forNode, LoopScope? loop, LexicalScope scope)
        {
            if (loop != null)
            {
                for (LoopScope? ancestor = loop; ancestor != null; ancestor = ancestor.Parent)
                {
                    if (ancestor.Kind != LoopKind.While && string.Equals(ancestor.VarName, forNode.VarName, StringComparison.Ordinal))
                    {
                        throw Error(forNode.Line, $"Nested @for iteration variable '{forNode.VarName}' conflicts with an enclosing loop variable in C# template mode. Use a distinct variable name.");
                    }
                }
            }
            LocalDeclarationStatementSyntax decl;
            try
            {
                SyntaxNode parsed = SyntaxFactory.ParseStatement(forNode.Declaration + ";", options: CSharpTranspiler.ParseOptions);
                var syntaxError = parsed.GetDiagnostics().FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error);
                if (syntaxError != null)
                {
                    throw Error(forNode.Line, $"Invalid @for initializer '{forNode.Declaration}': {syntaxError.GetMessage()}");
                }
                if (parsed is not LocalDeclarationStatementSyntax local || local.Declaration.Variables.Count != 1
                    || local.Declaration.Variables[0].Initializer == null || local.Modifiers.Count > 0)
                {
                    throw Error(forNode.Line, $"Unsupported @for initializer at line {forNode.Line}: '{forNode.Declaration}'. Declare a single loop variable with an initializer, e.g. 'var i = 0'.");
                }
                decl = local;
            }
            catch (CompileException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw Error(forNode.Line, $"Invalid @for initializer '{forNode.Declaration}': {ex.Message}");
            }
            string varName = decl.Declaration.Variables[0].Identifier.Text;
            string initRaw = decl.Declaration.Variables[0].Initializer!.Value.ToFullString().Trim();
            int loopId = _loops.Count;
            var scopeLoop = new LoopScope
            {
                Id = loopId,
                Kind = LoopKind.For,
                Parent = loop,
                VarName = varName,
                Line = forNode.Line,
                CollectionProbeRaw = forNode.Declaration,
                LoopVarProbeVar = $"__lv{loopId}",
                ForInitEmitRaw = RewriteScopeIdentifiers(initRaw, scope, sourceLoop: null, forNode.Line),
                ForConditionEmitRaw = RewriteScopeIdentifiers(forNode.Condition, scope, sourceLoop: null, forNode.Line),
                ForIncrementorEmitRaw = RewriteScopeIdentifiers(forNode.Incrementor, scope, sourceLoop: null, forNode.Line),
            };
            _loops.Add(scopeLoop);
            loop?.Children.Add(scopeLoop);

            _probeMain.Append("{\n");
            AppendLineDirective(_probeMain, forNode.Line);
            _probeMain.Append("for (").Append(forNode.Declaration).Append("; ").Append(forNode.Condition).Append("; ").Append(forNode.Incrementor).AppendLine(")");
            _probeMain.AppendLine("#line hidden");
            _probeMain.AppendLine("{");
            _probeMain.Append("var ").Append(scopeLoop.LoopVarProbeVar).Append(" = ").Append(varName).AppendLine(";");
            LexicalScope loopScope = scope.Child();
            loopScope.BindLoopVariable(varName, scopeLoop);
            var children = new List<MarkupNode>();
            WalkNodes(forNode.Children, scopeLoop, loopScope, children);
            _probeMain.AppendLine("}");
            _probeMain.AppendLine("}");
            return new MarkupForEach(varName, scopeLoop.WxmlCollectionExpr, children, forNode.Line);
        }

        private MarkupNode WalkWhile(MarkupWhile whileNode, LoopScope? loop, LexicalScope scope)
        {
            int loopId = _loops.Count;
            var scopeLoop = new LoopScope
            {
                Id = loopId,
                Kind = LoopKind.While,
                Parent = loop,
                VarName = $"__w{loopId}",
                Line = whileNode.Line,
                CollectionProbeRaw = whileNode.Condition,
                ForConditionEmitRaw = RewriteScopeIdentifiers(whileNode.Condition, scope, sourceLoop: null, whileNode.Line),
            };
            _loops.Add(scopeLoop);
            loop?.Children.Add(scopeLoop);

            _probeMain.Append("{\n");
            _probeMain.Append("var __guardW").Append(loopId).AppendLine(" = 0;");
            AppendLineDirective(_probeMain, whileNode.Line);
            _probeMain.Append("while (").Append(whileNode.Condition).AppendLine(")");
            _probeMain.AppendLine("#line hidden");
            _probeMain.AppendLine("{");
            _probeMain.Append("if (++__guardW").Append(loopId).AppendLine(" > 1000) break;");
            LexicalScope loopScope = scope.Child();
            var children = new List<MarkupNode>();
            WalkNodes(whileNode.Children, scopeLoop, loopScope, children);
            _probeMain.AppendLine("}");
            _probeMain.Append("}\n");
            return new MarkupForEach(scopeLoop.VarName, scopeLoop.WxmlCollectionExpr, children, whileNode.Line);
        }

        private MarkupNode WalkSwitch(MarkupSwitch switchNode, LoopScope? loop, LexicalScope scope)
        {
            string selector = switchNode.Expression.Trim();
            // Validate constant labels and selector compatibility via the probe switch statement.
            _probeMain.Append("{\n");
            AppendLineDirective(_probeMain, switchNode.Line);
            _probeMain.Append("switch (").Append(selector).Append(")\n{\n");
            int defaultCount = 0;
            foreach (MarkupSwitchSection section in switchNode.Sections)
            {
                if (section.IsDefault)
                {
                    defaultCount++;
                    _probeMain.AppendLine("    default:");
                    _probeMain.AppendLine("        break;");
                    continue;
                }
                string label = (section.Label ?? string.Empty).Trim();
                if (label.Length == 0)
                {
                    throw Error(section.Line, "Empty case label in @switch.");
                }
                if (Regex.IsMatch(label, @"\bwhen\b"))
                {
                    throw Error(section.Line, $"@switch case 'when' clauses are not supported in C# template mode yet: 'case {label}'. Use a constant case label.");
                }
                if (label.Contains("..", StringComparison.Ordinal))
                {
                    throw Error(section.Line, $"@switch range patterns are not supported in C# template mode yet: 'case {label}'. Use constant case labels.");
                }
                if (label[0] is '<' or '>' or '=' or '!' || label.StartsWith("not ", StringComparison.Ordinal))
                {
                    throw Error(section.Line, $"@switch relational/pattern labels are not supported in C# template mode yet: 'case {label}'. Use string/number/enum constant labels.");
                }
                _probeMain.Append("    case ").Append(label).AppendLine(":");
                _probeMain.AppendLine("        break;");
            }
            if (defaultCount > 1)
            {
                throw Error(switchNode.Line, "@switch has more than one 'default:' section.");
            }
            _probeMain.AppendLine("}");
            _probeMain.AppendLine("#line hidden");
            _probeMain.AppendLine("}");

            // Group stacked empty case labels with the following body and move default last.
            var grouped = new List<(List<string> Labels, bool HasDefault, List<MarkupNode> Children, int Line)>();
            var pendingLabels = new List<string>();
            bool pendingDefault = false;
            int pendingDefaultLine = switchNode.Line;
            foreach (MarkupSwitchSection section in switchNode.Sections)
            {
                if (section.Children.Count == 0)
                {
                    if (section.IsDefault)
                    {
                        pendingDefault = true;
                        pendingDefaultLine = section.Line;
                    }
                    else
                    {
                        pendingLabels.Add((section.Label ?? string.Empty).Trim());
                    }
                    continue;
                }
                var labels = new List<string>(pendingLabels);
                bool hasDefault = pendingDefault;
                if (section.IsDefault)
                {
                    hasDefault = true;
                    pendingDefaultLine = section.Line;
                }
                else
                {
                    labels.Add((section.Label ?? string.Empty).Trim());
                }
                pendingLabels.Clear();
                pendingDefault = false;
                grouped.Add((labels, hasDefault, section.Children, section.Line));
            }
            if (pendingLabels.Count > 0 && grouped.Count > 0)
            {
                grouped[^1].Labels.AddRange(pendingLabels);
            }

            var branches = new List<MarkupBranch>();
            var defaultBranches = new List<MarkupBranch>();
            foreach (var group in grouped)
            {
                if (group.HasDefault && group.Labels.Count == 0)
                {
                    defaultBranches.Add(new MarkupBranch(null, group.Children, group.Line));
                    continue;
                }
                string conditionRaw;
                if (group.HasDefault)
                {
                    conditionRaw = "true";
                }
                else
                {
                    conditionRaw = string.Join(" || ", group.Labels.Select(label => $"(({selector}) == ({label}))"));
                }
                branches.Add(new MarkupBranch(conditionRaw, group.Children, group.Line));
            }
            MarkupIf synthetic = new(branches.Concat(defaultBranches).ToList(), switchNode.Line);
            return WalkIf(synthetic, loop, scope);
        }

        private void RegisterStatementBlock(MarkupStatementBlock statementBlock, LoopScope? loop, LexicalScope scope)
        {
            BlockSyntax parsed;
            try
            {
                SyntaxNode node = SyntaxFactory.ParseStatement("{\n" + statementBlock.Code + "\n}", options: CSharpTranspiler.ParseOptions);
                var syntaxError = node.GetDiagnostics().FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error);
                if (syntaxError != null)
                {
                    throw Error(statementBlock.Line, "Invalid C# in inline '@{ ... }' statement block: " + syntaxError.GetMessage());
                }
                parsed = (BlockSyntax)node;
            }
            catch (InvalidCastException)
            {
                throw Error(statementBlock.Line, "Invalid inline '@{ ... }' statement block.");
            }

            int blockId = _blocks.Count;
            var plan = new BlockPlan
            {
                Id = blockId,
                Line = statementBlock.Line,
                RawCode = statementBlock.Code,
                Loop = loop,
                Guards = new List<GuardTerm>(_activeGuards),
            };

            foreach (StatementSyntax statement in parsed.Statements)
            {
                if (statement.DescendantNodesAndSelf().OfType<AwaitExpressionSyntax>().Any())
                {
                    throw Error(statementBlock.Line, "await inside inline '@{ ... }' statement blocks is not supported yet; move async work into a component method.");
                }

                switch (statement)
                {
                    case LocalDeclarationStatementSyntax local:
                    {
                        if (local.Modifiers.Count > 0)
                        {
                            throw Error(statementBlock.Line, "Modifiers on local declarations in inline '@{ ... }' blocks are not supported yet.");
                        }
                        foreach (VariableDeclaratorSyntax variable in local.Declaration.Variables)
                        {
                            if (variable.ArgumentList != null)
                            {
                                throw Error(statementBlock.Line, "ref locals in inline '@{ ... }' blocks are not supported yet.");
                            }
                            if (variable.Initializer == null)
                            {
                                throw Error(statementBlock.Line, $"Local '{variable.Identifier.Text}' in inline '@{{ ... }}' block must have an initializer.");
                            }
                            string name = variable.Identifier.Text;
                            if (plan.Locals.Any(l => string.Equals(l.Name, name, StringComparison.Ordinal)) || scope.ContainsName(name))
                            {
                                throw Error(statementBlock.Line, $"Local '{name}' redeclares an existing template variable in inline '@{{ ... }}' block.");
                            }
                            string initEmit = RewriteScopeIdentifiers(variable.Initializer.Value.ToFullString().Trim(), scope, sourceLoop: loop, statementBlock.Line);
                            var binding = new LocalBinding
                            {
                                Name = name,
                                FieldName = $"__tplL_{blockId}_{name}",
                                Block = plan,
                                Loop = loop,
                            };
                            plan.Locals.Add(binding);
                            if (loop != null)
                            {
                                plan.EmitStatements.Add($"__item.{binding.FieldName} = {initEmit};");
                                loop.Locals.Add(binding);
                                scope.BindLoopLocal(name, loop, binding.FieldName);
                            }
                            else
                            {
                                plan.EmitStatements.Add($"{binding.FieldName} = {initEmit};");
                                scope.BindField(name, binding.FieldName);
                            }
                            break;
                        }
                        break;
                    }
                    case ExpressionStatementSyntax expressionStatement:
                    {
                        if (expressionStatement.Expression.DescendantNodesAndSelf().OfType<DeclarationExpressionSyntax>().Any())
                        {
                            throw Error(statementBlock.Line, "out var declarations in inline '@{ ... }' blocks are not supported yet.");
                        }
                        string exprEmit = RewriteScopeIdentifiers(expressionStatement.Expression.ToFullString().Trim(), scope, sourceLoop: loop, statementBlock.Line);
                        plan.EmitStatements.Add(exprEmit + ";");
                        break;
                    }
                    case EmptyStatementSyntax:
                        break;
                    default:
                        throw Error(statementBlock.Line, $"Unsupported statement '{statement.Kind()}' in inline '@{{ ... }}' block. Supported: local declarations, assignments and expression statements.");
                }
            }

            AppendLineDirective(_probeMain, statementBlock.Line);
            plan.ProbeOffset = _probeMain.Length;
            plan.ProbeLength = statementBlock.Code.Length;
            _probeMain.Append(statementBlock.Code);
            if (!statementBlock.Code.EndsWith('\n')) _probeMain.Append('\n');
            _probeMain.AppendLine("#line hidden");
            _blocks.Add(plan);
            if (loop != null)
            {
                loop.Steps.Add(LoopStep.ForBlock(plan));
            }
        }

        private string RewriteRaw(string raw, int line, LoopScope? loop, LexicalScope scope)
        {
            List<RawSegment> segments = ScanRaw(raw, line);
            bool hasExpr = segments.Any(s => s.IsExpr);
            if (!hasExpr) return raw;
            var sb = new StringBuilder();
            foreach (RawSegment segment in segments)
            {
                if (!segment.IsExpr)
                {
                    sb.Append(segment.Text);
                    continue;
                }
                string exprText = segment.Text.Trim();
                if (exprText.Length == 0)
                {
                    throw Error(line, "Empty C# template expression.");
                }
                TemplateExpr expr = CreateExpr(exprText, line, loop, loop == null ? ExprKind.TopValue : ExprKind.LoopValue, scope);
                sb.Append("@(").Append(expr.Marker).Append(')');
            }
            return sb.ToString();
        }

        private TemplateExpr CreateExpr(string raw, int line, LoopScope? loop, ExprKind kind, LexicalScope scope)
        {
            raw = raw.Trim();
            ExpressionSyntax probeSyntax = ParseExpression(raw, line);
            if (probeSyntax.DescendantNodes().OfType<SingleVariableDesignationSyntax>()
                .Any(d => d.Identifier.Text != "_" && d.Ancestors().OfType<IsPatternExpressionSyntax>().Any()))
            {
                throw Error(line, "Pattern variable binders are only supported in @if conditions in C# template mode; use '@if (expr is Pattern name) { ... }' or a helper method.");
            }
            string emitRaw = RewriteScopeIdentifiers(raw, scope, sourceLoop: loop, line);
            int id = _nextId++;
            var expr = new TemplateExpr
            {
                Id = id,
                Kind = kind,
                Raw = raw,
                ProbeRaw = raw,
                EmitRaw = emitRaw,
                Line = line,
                Loop = loop,
                Marker = $"__AWA2WX_T_{id}__",
                ProbeVar = $"__p{id}",
                Guards = new List<GuardTerm>(_activeGuards),
            };
            if (kind == ExprKind.LoopKey && loop == null)
            {
                throw Error(line, "@key expression outside @foreach.");
            }
            _exprs.Add(expr);
            loop?.Exprs.Add(expr);
            AppendProbeExpr(expr);
            if (loop != null)
            {
                loop.Steps.Add(LoopStep.ForExpr(expr));
            }
            return expr;
        }

        private void AppendProbeExpr(TemplateExpr expr)
        {
            AppendLineDirective(_probeMain, expr.Line);
            _probeMain.Append("var ").Append(expr.ProbeVar).Append(" = ").Append(expr.ProbeRaw).AppendLine(";");
            _probeMain.AppendLine("#line hidden");
        }

        private ConditionPlan PrepareCondition(string rawOriginal, int line, LexicalScope scope, LoopScope? loop)
        {
            rawOriginal = rawOriginal.Trim();
            ExpressionSyntax syntax = ParseExpression(rawOriginal, line);
            List<SingleVariableDesignationSyntax> designations = syntax.DescendantNodes()
                .OfType<SingleVariableDesignationSyntax>()
                .Where(d => d.Identifier.Text != "_")
                .ToList();

            var binders = new List<BinderPlan>();
            string emitRaw = rawOriginal;
            string guardEmitRaw = rawOriginal;

            if (designations.Count > 0)
            {
                var patternToBinder = new Dictionary<PatternSyntax, BinderPlan>();
                var nameToBinder = new Dictionary<string, BinderPlan>(StringComparer.Ordinal);
                foreach (SingleVariableDesignationSyntax designation in designations)
                {
                    if (designation.Parent is not PatternSyntax pattern || pattern.Parent is not IsPatternExpressionSyntax isExpr)
                    {
                        throw Error(line, $"Pattern variable binder '{designation.Identifier.Text}' is nested inside a subpattern and is not supported in C# template mode yet.");
                    }
                    string strippedText = pattern switch
                    {
                        RecursivePatternSyntax recursive when recursive.Designation == designation
                            => recursive.WithDesignation(null).ToString(),
                        DeclarationPatternSyntax declaration when declaration.Designation == designation
                            => declaration.Type.WithoutTrivia().ToString(),
                        _ => throw Error(line, $"Pattern variable binder '{designation.Identifier.Text}' uses an unsupported pattern form in C# template mode yet."),
                    };
                    string name = designation.Identifier.Text;
                    if (nameToBinder.ContainsKey(name))
                    {
                        throw Error(line, $"Pattern variable binder '{name}' is declared more than once in the same @if condition.");
                    }
                    int binderId = _binders.Count;
                    var binder = new BinderPlan
                    {
                        Id = binderId,
                        Name = name,
                        Line = line,
                        Loop = loop,
                        OriginalIsExpression = isExpr,
                        StrippedPattern = strippedText,
                        Params = SnapshotBinderParams(scope, loop),
                    };
                    _binders.Add(binder);
                    binders.Add(binder);
                    patternToBinder[pattern] = binder;
                    nameToBinder[name] = binder;
                }

                var sourceNames = new Dictionary<string, BinderPlan>(nameToBinder, StringComparer.Ordinal);
                foreach (BinderPlan binder in binders)
                {
                    ExpressionSyntax sourceExpression = binder.OriginalIsExpression.Expression;
                    var sourceLookup = BuildLookup(scope, sourceLoop: null, nameToBinderOverride: sourceNames);
                    var sourceRewriter = new ScopeIdentifierRewriter(sourceLookup, excluded: null);
                    binder.SourceExpr = sourceRewriter.Visit(sourceExpression)?.ToString() ?? sourceExpression.ToString();
                }

                emitRaw = RewriteConditionSyntax(syntax, patternToBinder, nameToBinder, scope, sourceLoop: loop, line);
                guardEmitRaw = RewriteConditionSyntax(syntax, patternToBinder, nameToBinder, scope, sourceLoop: null, line);
            }
            else
            {
                emitRaw = RewriteScopeIdentifiers(rawOriginal, scope, sourceLoop: loop, line);
                guardEmitRaw = RewriteScopeIdentifiers(rawOriginal, scope, sourceLoop: null, line);
            }

            int id = _nextId++;
            var expr = new TemplateExpr
            {
                Id = id,
                Kind = loop == null ? ExprKind.TopCondition : ExprKind.LoopCondition,
                Raw = rawOriginal,
                ProbeRaw = rawOriginal,
                EmitRaw = emitRaw,
                GuardEmitRaw = guardEmitRaw,
                Line = line,
                Loop = loop,
                Marker = $"__AWA2WX_T_{id}__",
                ProbeVar = $"__p{id}",
                Guards = new List<GuardTerm>(_activeGuards),
                VisibleLoopLocals = loop == null ? new List<LocalBinding>() : scope.VisibleLoopLocals(loop),
            };
            _exprs.Add(expr);
            loop?.Exprs.Add(expr);
            if (loop != null)
            {
                loop.Steps.Add(LoopStep.ForExpr(expr));
            }
            return new ConditionPlan(expr, binders);
        }

        private string RewriteConditionSyntax(
            ExpressionSyntax syntax,
            Dictionary<PatternSyntax, BinderPlan> patternToBinder,
            Dictionary<string, BinderPlan> nameToBinder,
            LexicalScope scope,
            LoopScope? sourceLoop,
            int line)
        {
            Func<string, string?> lookup = name =>
            {
                if (nameToBinder.TryGetValue(name, out BinderPlan? binder)) return BinderToken(binder);
                return LookupScope(scope, name, sourceLoop);
            };
            var rewriter = new ConditionBinderRewriter(patternToBinder, lookup, excluded: null);
            return rewriter.Visit(syntax)?.ToString() ?? syntax.ToString();
        }

        private List<BinderParam> SnapshotBinderParams(LexicalScope scope, LoopScope? loop)
        {
            var result = new List<BinderParam>();
            if (loop == null) return result;
            foreach (LoopScope loopScope in loop.Chain())
            {
                List<LocalBinding> locals = scope.VisibleLoopLocals(loopScope);
                result.Add(new BinderParam(loopScope, locals));
            }
            return result;
        }

        private static string BinderToken(BinderPlan binder) => $"__AWA2WX_B_{binder.Id}__";
        private static string MatchToken(BinderPlan binder) => $"__AWA2WX_M_{binder.Id}__";

        private string? LookupScope(LexicalScope scope, string name, LoopScope? sourceLoop)
        {
            if (!scope.TryLookup(name, out ScopeBinding? binding) || binding == null) return null;
            return binding.Kind switch
            {
                ScopeBindingKind.OwnerField => binding.FieldName,
                ScopeBindingKind.Binder => BinderToken(binding.Binder!),
                ScopeBindingKind.LoopLocal => sourceLoop != null && binding.Loop == sourceLoop
                    ? $"__item.{binding.FieldName}"
                    : null,
                _ => null,
            };
        }

        private Func<string, string?> BuildLookup(LexicalScope scope, LoopScope? sourceLoop, Dictionary<string, BinderPlan>? nameToBinderOverride = null)
        {
            return name =>
            {
                if (nameToBinderOverride != null && nameToBinderOverride.TryGetValue(name, out BinderPlan? binder))
                {
                    return BinderToken(binder);
                }
                return LookupScope(scope, name, sourceLoop);
            };
        }

        private string RewriteScopeIdentifiers(string raw, LexicalScope scope, LoopScope? sourceLoop, int line)
        {
            raw = raw.Trim();
            ExpressionSyntax syntax = ParseExpression(raw, line);
            var rewriter = new ScopeIdentifierRewriter(BuildLookup(scope, sourceLoop), excluded: null);
            SyntaxNode? rewritten = rewriter.Visit(syntax);
            return rewritten?.ToString() ?? raw;
        }

        private string RewriteEventExpression(ExpressionSyntax node, LexicalScope scope, LoopScope? sourceLoop, HashSet<string>? excluded, int line)
        {
            var rewriter = new ScopeIdentifierRewriter(BuildLookup(scope, sourceLoop), excluded);
            return rewriter.Visit(node)?.ToString() ?? node.ToString();
        }

        private string RewriteEventBlockCaptures(BlockSyntax block, LexicalScope scope, HashSet<string>? excluded, int line)
        {
            var shadowed = new HashSet<string>(excluded ?? Enumerable.Empty<string>(), StringComparer.Ordinal);
            foreach (VariableDeclaratorSyntax declarator in block.DescendantNodes().OfType<VariableDeclaratorSyntax>())
            {
                shadowed.Add(declarator.Identifier.Text);
            }
            foreach (ForEachStatementSyntax forEach in block.DescendantNodes().OfType<ForEachStatementSyntax>())
            {
                shadowed.Add(forEach.Identifier.Text);
            }
            var rewriter = new ScopeIdentifierRewriter(BuildLookup(scope, sourceLoop: null), shadowed);
            return rewriter.Visit(block)?.ToString() ?? block.ToString();
        }

        private string ProcessEvent(MarkupAttr attr, int line, LoopScope? loop, LexicalScope scope)
        {
            string handler = attr.Value.Trim();
            if (handler.Length == 0)
            {
                throw Error(line, $"Empty event handler for '{attr.Name}'.");
            }
            if (SimpleIdentifierRegex.IsMatch(handler))
            {
                return handler;
            }
            string eventKey = attr.Name.Length > 3 ? attr.Name[3..] : string.Empty;
            ExpressionSyntax syntax = ParseExpression(handler, line);

            switch (syntax)
            {
                case ParenthesizedLambdaExpressionSyntax parenLambda:
                    return ProcessLambda(parenLambda.ParameterList.Parameters, parenLambda.Body, parenLambda.AsyncKeyword != default, eventKey, line, loop, scope);
                case SimpleLambdaExpressionSyntax simpleLambda:
                    return ProcessLambda(new[] { simpleLambda.Parameter }, simpleLambda.Body, simpleLambda.AsyncKeyword != default, eventKey, line, loop, scope);
                case InvocationExpressionSyntax invocation:
                    return ProcessInvocation(invocation, handler, line, loop, scope);
                case MemberAccessExpressionSyntax memberGroup:
                {
                    // Method group (e.g. Store.ClearFilters) -> generated wrapper that invokes it.
                    if (loop != null)
                    {
                        EnsureReceiverNotLoopDependent(memberGroup.Expression, scope, line);
                    }
                    string probe = handler + "()";
                    string receiver = RewriteEventExpression(memberGroup.Expression, scope, sourceLoop: null, excluded: null, line);
                    string effective = receiver + "." + memberGroup.Name + "()";
                    return CreateWrapperEvent(probe, effective, hasInputParam: false, inputParamName: null, line);
                }
                default:
                    throw Error(line, $"Unsupported event expression '{attr.Name}=\"{handler}\"'. Use Method, Method(args), a simple lambda, or a method group.");
            }
        }

        private string ProcessLambda(
            IEnumerable<ParameterSyntax> parameters,
            CSharpSyntaxNode body,
            bool isAsync,
            string eventKey,
            int line,
            LoopScope? loop,
            LexicalScope scope)
        {
            List<ParameterSyntax> paramList = parameters.ToList();
            if (paramList.Count > 1)
            {
                throw Error(line, "Lambda event handlers with more than one parameter are not supported in C# template mode yet.");
            }
            if (isAsync && loop != null)
            {
                throw Error(line, "Async lambda event handlers inside @foreach are not supported in C# template mode yet; move async work into a component method.");
            }

            if (body is BlockSyntax blockBody)
            {
                if (paramList.Count == 0)
                {
                    if (loop != null)
                    {
                        if (isAsync)
                        {
                            throw Error(line, "Async block lambda event handlers inside @foreach are not supported in C# template mode yet; move async work into a component method.");
                        }
                        if (blockBody.Statements.Count == 1 && blockBody.Statements[0] is ExpressionStatementSyntax singleStatement)
                        {
                            ExpressionSyntax singleExpr = singleStatement.Expression;
                            if (TryGetDiscardAssignment(singleExpr, out ExpressionSyntax? inner))
                            {
                                singleExpr = inner!;
                            }
                            if (singleExpr is InvocationExpressionSyntax loopInvocation)
                            {
                                return ProcessInvocation(loopInvocation, loopInvocation.ToString(), line, loop, scope);
                            }
                        }
                        throw Error(line, "Block lambda event handlers inside @foreach support a single component method call only in C# template mode yet.");
                    }
                    string blockProbe = blockBody.ToString();
                    string blockEffective = RewriteEventBlockCaptures(blockBody, scope, excluded: null, line);
                    return CreateWrapperEvent(blockProbe, blockEffective, hasInputParam: false, inputParamName: null, line, isBlockBody: true, asyncKeyword: isAsync);
                }

                ParameterSyntax blockParameter = paramList[0];
                string blockParamName = blockParameter.Identifier.Text;
                if (!InputLikeEvents.Contains(eventKey))
                {
                    throw Error(line, $"Lambda parameter '{blockParamName}' is only supported for input-like events in C# template mode yet (input/change/confirm/blur/focus).");
                }
                if (loop != null)
                {
                    throw Error(line, "Input lambda event handlers inside @foreach are not supported in C# template mode yet.");
                }
                string inputBlockProbe = blockBody.ToString();
                string inputBlockEffective = RewriteEventBlockCaptures(blockBody, scope, new HashSet<string>(StringComparer.Ordinal) { blockParamName }, line);
                return CreateWrapperEvent(inputBlockProbe, inputBlockEffective, hasInputParam: true, inputParamName: blockParamName, line, isBlockBody: true, asyncKeyword: isAsync);
            }

            if (body is not ExpressionSyntax bodyExpr)
            {
                throw Error(line, "Unsupported lambda event body in C# template mode.");
            }

            if (paramList.Count == 0)
            {
                if (bodyExpr is InvocationExpressionSyntax invocation
                    && (invocation.Expression is IdentifierNameSyntax || invocation.Expression is MemberAccessExpressionSyntax))
                {
                    return ProcessInvocation(invocation, invocation.ToString(), line, loop, scope);
                }
                if (loop != null)
                {
                    ExpressionSyntax bare = bodyExpr;
                    if (TryGetDiscardAssignment(bodyExpr, out ExpressionSyntax? innerLoop))
                    {
                        bare = innerLoop!;
                    }
                    if (bare is InvocationExpressionSyntax loopInvocation
                        && (loopInvocation.Expression is IdentifierNameSyntax || loopInvocation.Expression is MemberAccessExpressionSyntax))
                    {
                        return ProcessInvocation(loopInvocation, loopInvocation.ToString(), line, loop, scope);
                    }
                    throw Error(line, "Lambda event handlers inside @foreach are only supported for simple component method calls in C# template mode.");
                }
                string exprProbe = bodyExpr.ToString();
                ExpressionSyntax effectiveNode = bodyExpr;
                if (TryGetDiscardAssignment(bodyExpr, out ExpressionSyntax? inner))
                {
                    effectiveNode = inner!;
                }
                string exprEffective = RewriteEventExpression(effectiveNode, scope, sourceLoop: null, excluded: null, line);
                return CreateWrapperEvent(exprProbe, exprEffective, hasInputParam: false, inputParamName: null, line, isBlockBody: false, asyncKeyword: isAsync);
            }

            ParameterSyntax parameter = paramList[0];
            string paramName = parameter.Identifier.Text;
            if (!InputLikeEvents.Contains(eventKey))
            {
                throw Error(line, $"Lambda parameter '{paramName}' is only supported for input-like events in C# template mode yet (input/change/confirm/blur/focus).");
            }
            if (loop != null)
            {
                throw Error(line, "Input lambda event handlers inside @foreach are not supported in C# template mode yet.");
            }
            string probeBody = bodyExpr.ToString();
            ExpressionSyntax lambdaEffectiveNode = bodyExpr;
            if (TryGetDiscardAssignment(bodyExpr, out ExpressionSyntax? lambdaInner))
            {
                lambdaEffectiveNode = lambdaInner!;
            }
            string lambdaEffective = RewriteEventExpression(lambdaEffectiveNode, scope, sourceLoop: null, excluded: new HashSet<string>(StringComparer.Ordinal) { paramName }, line);
            return CreateWrapperEvent(probeBody, lambdaEffective, hasInputParam: true, inputParamName: paramName, line, isBlockBody: false, asyncKeyword: isAsync);
        }

        private void EnsureReceiverNotLoopDependent(ExpressionSyntax receiver, LexicalScope scope, int line)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (IdentifierNameSyntax identifier in receiver.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>())
            {
                if (!IsIdentifierReference(identifier)) continue;
                string name = identifier.Identifier.Text;
                if (!scope.TryLookup(name, out ScopeBinding? binding) || binding == null) continue;
                if (binding.Kind is ScopeBindingKind.LoopLocal or ScopeBindingKind.LoopVariable) names.Add(name);
                if (binding.Kind == ScopeBindingKind.Binder && binding.Binder!.Loop != null) names.Add(name);
            }
            if (names.Count > 0)
            {
                throw Error(line, "Member event calls inside @foreach are not supported when the receiver references loop variables or loop-scoped locals in C# template mode yet. Use a component method directly.");
            }
        }

        private string ProcessInvocation(InvocationExpressionSyntax invocation, string originalText, int line, LoopScope? loop, LexicalScope scope)
        {
            if (invocation.ArgumentList.Arguments.Any(a => a.NameColon != null || a.RefKindKeyword != default))
            {
                throw Error(line, "Named/ref arguments in event calls are not supported in C# template mode yet.");
            }
            if (invocation.Expression is IdentifierNameSyntax methodId)
            {
                string methodName = methodId.Identifier.Text;
                List<ArgumentSyntax> args = invocation.ArgumentList.Arguments.ToList();
                if (args.Count == 0)
                {
                    return methodName;
                }
                if (args.Count > 4)
                {
                    throw Error(line, $"Event call '{originalText}' passes more than 4 arguments; the runtime supports up to 4.");
                }
                var eventArgs = new List<EventArg>();
                foreach (ArgumentSyntax arg in args)
                {
                    string rawArg = arg.Expression.ToString().Trim();
                    if (rawArg == "null")
                    {
                        eventArgs.Add(new EventArg { Literal = "null" });
                    }
                    else
                    {
                        TemplateExpr argExpr = CreateExpr(rawArg, line, loop, loop == null ? ExprKind.TopValue : ExprKind.LoopValue, scope);
                        eventArgs.Add(new EventArg { Expr = argExpr });
                    }
                }
                int id = _nextId++;
                int eventId = _events.Count;
                var plan = new EventPlan
                {
                    Id = eventId,
                    Line = line,
                    Kind = EventKind.Dispatch,
                    MethodName = methodName,
                    Marker = $"__AWA2WX_E_{eventId}__",
                };
                _ = id;
                plan.Args.AddRange(eventArgs);
                _events.Add(plan);
                _processedEventCount++;
                return plan.Marker!;
            }
            if (invocation.Expression is MemberAccessExpressionSyntax member)
            {
                if (loop == null)
                {
                    string probe = invocation.WithoutTrivia().ToString();
                    string effective = RewriteEventExpression(invocation, scope, sourceLoop: null, excluded: null, line);
                    return CreateWrapperEvent(probe, effective, hasInputParam: false, inputParamName: null, line);
                }

                List<ArgumentSyntax> args = invocation.ArgumentList.Arguments.ToList();
                if (args.Count > 4)
                {
                    throw Error(line, $"Event call '{originalText}' passes more than 4 arguments; the runtime supports up to 4.");
                }
                EnsureReceiverNotLoopDependent(member.Expression, scope, line);
                var wrapperArgs = new List<EventArg>();
                foreach (ArgumentSyntax arg in args)
                {
                    string rawArg = arg.Expression.ToString().Trim();
                    if (rawArg == "null" || rawArg.Length == 0)
                    {
                        throw Error(line, $"Unsupported event argument '{rawArg}' for member call '{originalText}' inside @foreach in C# template mode yet.");
                    }
                    TemplateExpr argExpr = CreateExpr(rawArg, line, loop, ExprKind.LoopValue, scope);
                    wrapperArgs.Add(new EventArg { Expr = argExpr });
                }
                string receiver = RewriteEventExpression(member.Expression, scope, sourceLoop: null, excluded: null, line);
                List<string> paramNames = Enumerable.Range(0, wrapperArgs.Count).Select(k => $"__p{k}").ToList();
                string effectiveCall = receiver + "." + member.Name + "(" + string.Join(", ", paramNames) + ")";
                int eventId = _events.Count;
                string marker = $"__AWA2WX_E_{eventId}__";
                string probeBody = invocation.WithoutTrivia().ToString();
                CreateWrapperEvent(
                    probeBody,
                    effectiveCall,
                    hasInputParam: false,
                    inputParamName: null,
                    line,
                    isBlockBody: false,
                    asyncKeyword: false,
                    wrapperArgs: wrapperArgs,
                    emitDispatchHandler: true,
                    marker: marker);
                return marker;
            }
            throw Error(line, $"Unsupported event invocation '{originalText}'.");
        }

        private string CreateWrapperEvent(
            string probeBodyText,
            string effectiveBodyText,
            bool hasInputParam,
            string? inputParamName,
            int line,
            bool isBlockBody = false,
            bool asyncKeyword = false,
            List<EventArg>? wrapperArgs = null,
            bool emitDispatchHandler = false,
            string? marker = null)
        {
            int eventId = _events.Count;
            var plan = new EventPlan
            {
                Id = eventId,
                Line = line,
                Kind = EventKind.Wrapper,
                ProbeBody = probeBodyText,
                EffectiveBody = effectiveBodyText,
                HasInputParam = hasInputParam,
                InputParamName = inputParamName,
                IsBlockBody = isBlockBody,
                AsyncKeyword = asyncKeyword,
                EmitDispatchHandler = emitDispatchHandler,
                Marker = marker,
            };
            if (wrapperArgs != null) plan.Args.AddRange(wrapperArgs);
            _events.Add(plan);
            _processedEventCount++;
            AppendEventProbe(plan, asyncKeyword, hasInputParam, inputParamName);
            return emitDispatchHandler ? marker! : plan.WrapperName;
        }

        private void AppendEventProbe(EventPlan evt, bool asyncKeyword, bool hasInputParam, string? inputParamName)
        {
            AppendLineDirective(_probeMain, evt.Line);
            if (hasInputParam)
            {
                _probeMain.AppendLine("{");
                _probeMain.Append("AwAUI.InputEvent ").Append(inputParamName).AppendLine(" = null;");
            }
            string actionType = asyncKeyword ? "System.Func<System.Threading.Tasks.Task>" : "System.Action";
            _probeMain.Append(actionType).Append(" __act").Append(evt.Id).Append(" = ")
                .Append(asyncKeyword ? "async " : string.Empty).Append("() => ")
                .Append(evt.ProbeBody).AppendLine(";");
            if (hasInputParam)
            {
                _probeMain.AppendLine("}");
            }
            _probeMain.AppendLine("#line hidden");
        }

        private static bool TryGetDiscardAssignment(ExpressionSyntax expr, out ExpressionSyntax? inner)
        {
            if (expr is AssignmentExpressionSyntax assign
                && assign.IsKind(SyntaxKind.SimpleAssignmentExpression)
                && assign.Left is IdentifierNameSyntax id
                && id.Identifier.Text == "_")
            {
                inner = assign.Right;
                return true;
            }
            inner = null;
            return false;
        }

        private ExpressionSyntax ParseExpression(string raw, int line)
        {
            ExpressionSyntax expr = SyntaxFactory.ParseExpression(raw, options: CSharpTranspiler.ParseOptions);
            if (expr.ContainsDiagnostics)
            {
                string message = expr.GetDiagnostics().FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error)?.GetMessage() ?? "syntax error";
                throw Error(line, $"Invalid C# template expression '{raw}': {message}");
            }
            return expr;
        }

        private CompileException Error(int line, string message)
        {
            return new CompileException($"{_pathDisplay}:{line}: {message}");
        }

        // ------------------------------------------------------------ phase 2: probe compile + resolve

        private void ResolveAll()
        {
            string probeSource = BuildProbeSource();
            CSharpParseOptions parseOptions = CSharpTranspiler.ParseOptions;
            var trees = new List<SyntaxTree>();
            foreach (CSharpSourceFile source in _baseSources)
            {
                SyntaxTree tree = CSharpSyntaxTree.ParseText(source.Text, parseOptions, source.Path, Encoding.UTF8);
                var syntaxError = tree.GetDiagnostics().FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error);
                if (syntaxError != null)
                {
                    throw new CompileException("C# syntax error: " + CSharpTranspiler.FormatDiagnostic(syntaxError));
                }
                trees.Add(tree);
            }
            SyntaxTree preludeTree = CSharpSyntaxTree.ParseText(CSharpTranspiler.PreludeText, parseOptions, "__awa2wx_prelude__.cs", Encoding.UTF8);
            trees.Add(preludeTree);
            string probePath = "__awa2wx_template_probe__.g.cs";
            SyntaxTree probeTree = CSharpSyntaxTree.ParseText(probeSource, parseOptions, probePath, Encoding.UTF8);
            trees.Add(probeTree);

            CSharpCompilation compilation = CSharpTranspiler.CreateCompilation("Awa2WxTemplateProbe", trees);
            List<Microsoft.CodeAnalysis.Diagnostic> errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
            if (errors.Count > 0)
            {
                var baseErrors = errors.Where(e => e.Location.SourceTree != probeTree).ToList();
                if (baseErrors.Count > 0)
                {
                    throw new CompileException("C# compile error: " + string.Join("; ", baseErrors.Take(5).Select(CSharpTranspiler.FormatDiagnostic)));
                }
                Microsoft.CodeAnalysis.Diagnostic first = errors[0];
                FileLinePositionSpan span = first.Location.GetMappedLineSpan();
                string where;
                if (span.IsValid && !string.IsNullOrEmpty(span.Path))
                {
                    where = $"{span.Path}:{span.StartLinePosition.Line + 1}: {first.GetMessage()} [{first.Id}]";
                }
                else
                {
                    FileLinePositionSpan raw = first.Location.GetLineSpan();
                    where = $"{raw.Path}:{raw.StartLinePosition.Line + 1}: {first.GetMessage()} [{first.Id}]";
                }
                throw new CompileException($"C# template expression error at {where}");
            }

            SyntaxNode root = probeTree.GetRoot();
            SemanticModel model = compilation.GetSemanticModel(probeTree);
            var declarators = new Dictionary<string, VariableDeclaratorSyntax>(StringComparer.Ordinal);
            foreach (VariableDeclaratorSyntax declarator in root.DescendantNodes().OfType<VariableDeclaratorSyntax>())
            {
                declarators[declarator.Identifier.Text] = declarator;
            }

            foreach (TemplateExpr expr in _exprs)
            {
                if (expr.SkipProbe) continue;
                ExpressionSyntax probeNode;
                if (expr.ProbeOffset >= 0)
                {
                    probeNode = FindExpressionAtOffset(root, _probeMainSourceOffset + expr.ProbeOffset)
                        ?? throw Error(expr.Line, $"Could not resolve template condition '{expr.Raw}'.");
                }
                else
                {
                    if (!declarators.TryGetValue(expr.ProbeVar, out VariableDeclaratorSyntax? declarator)
                        || declarator.Initializer == null)
                    {
                        throw Error(expr.Line, $"Could not resolve template expression '{expr.Raw}'.");
                    }
                    probeNode = declarator.Initializer.Value;
                }
                expr.ProbeNode = probeNode;
                expr.ProbeModel = model;
                TypeInfo info = model.GetTypeInfo(probeNode);
                ITypeSymbol? type = info.Type ?? info.ConvertedType;
                expr.ResolvedType = type;
                if (expr.Kind is ExprKind.TopCondition or ExprKind.LoopCondition)
                {
                    if (type == null || type.SpecialType != SpecialType.System_Boolean)
                    {
                        throw Error(expr.Line, $"@if condition '{expr.Raw}' must be a bool expression in C# template mode.");
                    }
                }
            }

            foreach (LoopScope loop in _loops)
            {
                if (loop.Kind == LoopKind.While)
                {
                    loop.ElementTypeText = "int";
                    continue;
                }
                if (loop.Kind == LoopKind.ForEach)
                {
                    if (!declarators.TryGetValue(loop.CollectionProbeVar, out VariableDeclaratorSyntax? collectionDeclarator)
                        || collectionDeclarator.Initializer == null)
                    {
                        throw Error(loop.Line, "Could not resolve @foreach collection expression.");
                    }
                    ITypeSymbol? collectionType = model.GetTypeInfo(collectionDeclarator.Initializer.Value).Type;
                    if (collectionType == null || collectionType.TypeKind == TypeKind.Error)
                    {
                        throw Error(loop.Line, $"Could not determine collection type for @foreach over '{loop.CollectionProbeRaw}'.");
                    }
                    string collectionDisplay = TypeDisplay(collectionType);
                    if (collectionDisplay.Contains("anonymous", StringComparison.OrdinalIgnoreCase))
                    {
                        throw Error(loop.Line, "@foreach over an anonymous type is not supported in C# template mode yet. Introduce a named record/class in @code.");
                    }
                    loop.CollectionTypeText = collectionDisplay;
                }

                if (!declarators.TryGetValue(loop.LoopVarProbeVar, out VariableDeclaratorSyntax? loopVarDeclarator)
                    || loopVarDeclarator.Initializer?.Value is not IdentifierNameSyntax loopVarIdentifier)
                {
                    throw Error(loop.Line, $"Could not resolve @{(loop.Kind == LoopKind.For ? "for" : "foreach")} iteration variable type.");
                }
                ITypeSymbol? elementType = model.GetTypeInfo(loopVarIdentifier).Type ?? model.GetTypeInfo(loopVarIdentifier).ConvertedType;
                if (elementType == null || elementType.TypeKind == TypeKind.Error)
                {
                    throw Error(loop.Line, $"Could not determine element type for @foreach over '{loop.CollectionProbeRaw}'.");
                }
                string elementDisplay = TypeDisplay(elementType);
                if (elementDisplay.Contains("anonymous", StringComparison.OrdinalIgnoreCase))
                {
                    throw Error(loop.Line, "@foreach over an anonymous type is not supported in C# template mode yet. Introduce a named record/class in @code.");
                }
                loop.ElementTypeText = elementDisplay;
                loop.VarSymbol = model.GetSymbolInfo(loopVarIdentifier).Symbol;
            }

            foreach (BinderPlan binder in _binders)
            {
                if (!declarators.TryGetValue(binder.ProbeVar, out VariableDeclaratorSyntax? binderDeclarator)
                    || binderDeclarator.Initializer?.Value is not IdentifierNameSyntax binderIdentifier)
                {
                    throw Error(binder.Line, $"Could not resolve pattern variable binder '{binder.Name}'.");
                }
                ITypeSymbol? type = model.GetTypeInfo(binderIdentifier).Type ?? model.GetTypeInfo(binderIdentifier).ConvertedType;
                if (type == null || type.TypeKind == TypeKind.Error)
                {
                    throw Error(binder.Line, $"Could not determine pattern variable binder type for '{binder.Name}'.");
                }
                string display = TypeDisplay(type);
                if (display.Contains("anonymous", StringComparison.OrdinalIgnoreCase))
                {
                    throw Error(binder.Line, $"Pattern variable binder '{binder.Name}' has an anonymous type, which is not supported in C# template mode yet.");
                }
                binder.TypeText = display;
            }

            foreach (BlockPlan block in _blocks)
            {
                int blockStart = _probeMainSourceOffset + block.ProbeOffset;
                List<VariableDeclaratorSyntax> blockDeclarators = root.DescendantNodes()
                    .OfType<VariableDeclaratorSyntax>()
                    .Where(d => d.SpanStart >= blockStart && d.SpanStart < blockStart + block.ProbeLength)
                    .ToList();
                foreach (LocalBinding local in block.Locals)
                {
                    VariableDeclaratorSyntax? declarator = blockDeclarators
                        .FirstOrDefault(d => string.Equals(d.Identifier.Text, local.Name, StringComparison.Ordinal));
                    if (declarator == null)
                    {
                        throw Error(block.Line, $"Could not resolve inline statement variable '{local.Name}'.");
                    }
                    ExpressionSyntax? localInit = declarator.Initializer?.Value;
                    ITypeSymbol? type = (model.GetDeclaredSymbol(declarator) as ILocalSymbol)?.Type
                        ?? (localInit != null ? model.GetTypeInfo(localInit).Type : null);
                    if (type == null || type.TypeKind == TypeKind.Error)
                    {
                        throw Error(block.Line, $"Could not determine type of inline statement variable '{local.Name}'.");
                    }
                    string display = TypeDisplay(type);
                    if (display.Contains("anonymous", StringComparison.OrdinalIgnoreCase))
                    {
                        throw Error(block.Line, $"Inline statement variable '{local.Name}' has an anonymous type, which is not supported in C# template mode yet.");
                    }
                    local.TypeText = display;
                }
            }

            foreach (EventPlan evt in _events.Where(e => e.Kind == EventKind.Wrapper))
            {
                string probeLocal = $"__act{evt.Id}";
                if (!declarators.TryGetValue(probeLocal, out VariableDeclaratorSyntax? declarator)
                    || declarator.Initializer?.Value is not LambdaExpressionSyntax lambda)
                {
                    throw Error(evt.Line, "Could not resolve lambda event expression.");
                }
                evt.AsyncKeyword = lambda.AsyncKeyword != default || evt.AsyncKeyword;
                if (lambda.Body is ExpressionSyntax lambdaBody)
                {
                    ExpressionSyntax effective = lambdaBody;
                    if (TryGetDiscardAssignment(lambdaBody, out ExpressionSyntax? inner))
                    {
                        effective = inner!;
                    }
                    ITypeSymbol? type = model.GetTypeInfo(effective).Type ?? model.GetTypeInfo(effective).ConvertedType;
                    evt.IsAsync = evt.AsyncKeyword || IsTaskLike(type);
                    evt.AwaitAlreadyPresent = effective.DescendantNodesAndSelf().OfType<AwaitExpressionSyntax>().Any();
                }
                else if (lambda.Body is BlockSyntax blockBody)
                {
                    evt.IsBlockBody = true;
                    evt.IsAsync = evt.AsyncKeyword || blockBody.DescendantNodes().OfType<AwaitExpressionSyntax>().Any();
                    evt.AwaitAlreadyPresent = true;
                }
            }

            FinalizePlaceholders();
            AssignLowerings();
        }

        private static ExpressionSyntax? FindExpressionAtOffset(SyntaxNode root, int offset)
        {
            foreach (ExpressionSyntax node in root.DescendantNodes().OfType<ExpressionSyntax>())
            {
                if (node.SpanStart == offset) return node;
            }
            return null;
        }

        private static bool IsTaskLike(ITypeSymbol? type)
        {
            for (ITypeSymbol? t = type; t != null; t = t.BaseType)
            {
                if (t is INamedTypeSymbol named
                    && named.Name == "Task"
                    && named.ContainingNamespace?.ToDisplayString() == "System.Threading.Tasks")
                {
                    return true;
                }
            }
            return false;
        }

        private string BinderCall(BinderPlan binder, bool match, LoopScope? targetLoop)
        {
            var args = new List<string>();
            foreach (BinderParam param in binder.Params)
            {
                LoopScope loop = param.Loop;
                if (loop.Kind != LoopKind.While)
                {
                    args.Add(loop.VarName);
                }
                foreach (LocalBinding local in param.Locals)
                {
                    args.Add(local.Loop == targetLoop ? $"__item.{local.FieldName}" : local.Name);
                }
            }
            string name = match ? binder.MatchName : binder.AccessorName;
            return $"{name}({string.Join(", ", args)})";
        }

        private string ReplaceBinderTokens(string text, LoopScope? targetLoop)
        {
            if (text.IndexOf("__AWA2WX_", StringComparison.Ordinal) < 0) return text;
            string result = text;
            foreach (BinderPlan binder in _binders)
            {
                result = result.Replace($"__AWA2WX_B_{binder.Id}__", BinderCall(binder, match: false, targetLoop), StringComparison.Ordinal);
                result = result.Replace($"__AWA2WX_M_{binder.Id}__", BinderCall(binder, match: true, targetLoop), StringComparison.Ordinal);
            }
            return result;
        }

        private void FinalizePlaceholders()
        {
            foreach (TemplateExpr expr in _exprs)
            {
                expr.EmitRaw = ReplaceBinderTokens(expr.EmitRaw, expr.Loop);
                if (expr.GuardEmitRaw != null)
                {
                    expr.GuardEmitRaw = ReplaceBinderTokens(expr.GuardEmitRaw, targetLoop: null);
                }
            }
            foreach (BlockPlan block in _blocks)
            {
                for (int i = 0; i < block.EmitStatements.Count; i++)
                {
                    block.EmitStatements[i] = ReplaceBinderTokens(block.EmitStatements[i], block.Loop);
                }
            }
            foreach (BinderPlan binder in _binders)
            {
                binder.SourceExpr = ReplaceBinderTokens(binder.SourceExpr, targetLoop: null);
            }
            foreach (LoopScope loop in _loops)
            {
                loop.CollectionEmitRaw = ReplaceBinderTokens(loop.CollectionEmitRaw, loop);
                loop.ForInitEmitRaw = ReplaceBinderTokens(loop.ForInitEmitRaw, loop);
                loop.ForConditionEmitRaw = ReplaceBinderTokens(loop.ForConditionEmitRaw, loop);
                loop.ForIncrementorEmitRaw = ReplaceBinderTokens(loop.ForIncrementorEmitRaw, loop);
            }
            foreach (EventPlan evt in _events.Where(e => e.Kind == EventKind.Wrapper))
            {
                evt.EffectiveBody = ReplaceBinderTokens(evt.EffectiveBody, targetLoop: null);
            }
        }

        private void AssignLowerings()
        {
            foreach (TemplateExpr expr in _exprs)
            {
                if (expr.SkipProbe)
                {
                    expr.Resolved = "null";
                    continue;
                }
                if (expr.Kind is ExprKind.TopValue or ExprKind.TopCondition)
                {
                    if (TryGetSimpleMemberPath(expr.ProbeNode, out List<IdentifierNameSyntax>? path, out _))
                    {
                        ISymbol? rootSymbol = expr.ProbeModel!.GetSymbolInfo(path![0]).Symbol;
                        if (IsPublicViewMember(rootSymbol) && !IsForbiddenSimplePath(path, expr.EmitRaw))
                        {
                            expr.KeepSimple = true;
                            expr.Resolved = expr.EmitRaw;
                            continue;
                        }
                    }
                    expr.TopPropertyName = expr.Kind == ExprKind.TopCondition
                        ? $"__tpl_cond_{expr.Id}"
                        : $"__tpl_{expr.Id}";
                    expr.Resolved = expr.TopPropertyName;
                    continue;
                }

                LoopScope loop = expr.Loop!;
                List<IdentifierNameSyntax>? loopPath = null;
                bool foundLoopPath = TryGetSimpleMemberPath(expr.ProbeNode, out loopPath, out bool isMemberAccess);
                LoopScope? targetLoop = null;
                if (expr.Kind != ExprKind.LoopCondition
                    && foundLoopPath
                    && isMemberAccess
                    && loopPath != null
                    && loopPath.Count == 2)
                {
                    string rootName = loopPath[0].Identifier.Text;
                    foreach (LoopScope candidate in loop.Chain())
                    {
                        if (candidate.Kind != LoopKind.While && string.Equals(candidate.VarName, rootName, StringComparison.Ordinal))
                        {
                            targetLoop = candidate;
                            break;
                        }
                    }
                }
                if (targetLoop != null)
                {
                    string propertyName = loopPath![1].Identifier.Text;
                    if (!propertyName.StartsWith("__", StringComparison.Ordinal))
                    {
                        if (!targetLoop.MemberProps.TryGetValue(propertyName, out WrapperProp? memberProp))
                        {
                            memberProp = new WrapperProp
                            {
                                Name = propertyName,
                                Expr = expr,
                                Raw = expr.EmitRaw,
                                Line = expr.Line,
                                IsPassthroughMember = true,
                            };
                            targetLoop.WrapperProps.Add(memberProp);
                            targetLoop.MemberProps[propertyName] = memberProp;
                        }
                        expr.WrapperProp = memberProp;
                        expr.KeepSimple = true;
                        expr.Resolved = $"{targetLoop.VarName}.{propertyName}";
                        continue;
                    }
                }
                string computedName = expr.Kind switch
                {
                    ExprKind.LoopCondition => $"__tpl_cond_{expr.Id}",
                    ExprKind.LoopKey => $"__key_{expr.Id}",
                    _ => $"__tpl_{expr.Id}",
                };
                var computed = new WrapperProp
                {
                    Name = computedName,
                    Expr = expr,
                    Raw = expr.EmitRaw,
                    Line = expr.Line,
                };
                loop.WrapperProps.Add(computed);
                expr.WrapperProp = computed;
                expr.Resolved = $"{loop.VarName}.{computedName}";
            }

            foreach (TemplateExpr expr in _exprs)
            {
                _replacements[expr.Marker] = expr.Resolved ?? string.Empty;
            }

            foreach (EventPlan evt in _events)
            {
                if (evt.Kind == EventKind.Dispatch || evt.EmitDispatchHandler)
                {
                    var args = evt.Args.Select(a => a.Literal ?? a.Expr?.Resolved ?? "null");
                    string method = evt.Kind == EventKind.Dispatch ? evt.MethodName : evt.WrapperName;
                    string finalHandler = method + "(" + string.Join(", ", args) + ")";
                    _replacements[evt.Marker!] = finalHandler;
                    evt.FinalHandler = finalHandler;
                }
            }
        }

        private static bool TryGetSimpleMemberPath(ExpressionSyntax? node, out List<IdentifierNameSyntax>? path, out bool isMemberAccess)
        {
            path = null;
            isMemberAccess = false;
            if (node == null) return false;
            var names = new List<IdentifierNameSyntax>();
            ExpressionSyntax current = node;
            while (true)
            {
                if (current is IdentifierNameSyntax id)
                {
                    names.Insert(0, id);
                    path = names;
                    isMemberAccess = names.Count > 1;
                    return true;
                }
                if (current is MemberAccessExpressionSyntax member
                    && member.IsKind(SyntaxKind.SimpleMemberAccessExpression)
                    && member.Name is IdentifierNameSyntax name)
                {
                    names.Insert(0, name);
                    current = member.Expression;
                    continue;
                }
                return false;
            }
        }

        private static bool IsPublicViewMember(ISymbol? symbol)
        {
            return symbol switch
            {
                IPropertySymbol property => property.DeclaredAccessibility == Accessibility.Public
                    && !property.IsStatic && !property.IsIndexer && property.GetMethod != null,
                IFieldSymbol field => field.DeclaredAccessibility == Accessibility.Public
                    && !field.IsStatic && !field.IsConst,
                _ => false,
            };
        }

        private static bool IsForbiddenSimplePath(List<IdentifierNameSyntax> path, string emitRaw)
        {
            if (Expr.ContainsForbidden(emitRaw)) return true;
            foreach (IdentifierNameSyntax segment in path)
            {
                string name = segment.Identifier.Text;
                if (name is "Store" or "LensText" or "Invariant") return true;
            }
            return false;
        }

        private string BuildProbeSource()
        {
            var sb = new StringBuilder();
            sb.AppendLine("// Generated template expression probe — do not edit by hand.");
            foreach (string usingLine in _usings) sb.Append("using ").Append(usingLine).AppendLine(";");
            sb.AppendLine();
            sb.Append("namespace ").Append(_ns).AppendLine(";");
            sb.AppendLine();
            sb.Append("public partial class ").Append(_className).AppendLine();
            sb.AppendLine("{");

            sb.AppendLine("    void __awa2wx_probe_main()");
            sb.AppendLine("    {");
            _probeMainSourceOffset = sb.Length;
            sb.Append(_probeMain);
            sb.AppendLine("    }");
            sb.AppendLine();

            sb.AppendLine("}");
            return sb.ToString();
        }

        private void AppendLineDirective(StringBuilder sb, int line)
        {
            sb.Append("#line ").Append(line).Append(" \"").Append(EscapeLinePath(_markupPath)).AppendLine("\"");
        }

        private static string EscapeLinePath(string path)
        {
            return path.Replace("\\", "\\\\").Replace("\"", "\\\"");
        }

        // ------------------------------------------------------------ phase 3: final AST + generated C#

        private List<MarkupNode> ResolveNodes(List<MarkupNode> nodes)
        {
            var result = new List<MarkupNode>();
            foreach (MarkupNode node in nodes)
            {
                result.Add(ResolveNode(node));
            }
            return result;
        }

        private MarkupNode ResolveNode(MarkupNode node)
        {
            switch (node)
            {
                case MarkupText text:
                    return new MarkupText(ReplaceMarkers(text.Raw), text.Line);
                case MarkupStatementBlock statementBlock:
                    return statementBlock;
                case MarkupElement element:
                {
                    var attrs = new List<MarkupAttr>();
                    foreach (MarkupAttr attr in element.Attrs)
                    {
                        attrs.Add(new MarkupAttr(attr.Name, ReplaceMarkers(attr.Value), attr.HasValue));
                    }
                    var children = new List<MarkupNode>();
                    foreach (MarkupNode child in element.Children) children.Add(ResolveNode(child));
                    return new MarkupElement(element.Tag, attrs, children, element.Line);
                }
                case MarkupIf ifNode:
                {
                    var branches = new List<MarkupBranch>();
                    foreach (MarkupBranch branch in ifNode.Branches)
                    {
                        string? condition = branch.Condition == null ? null : ReplaceMarkers(branch.Condition);
                        var children = new List<MarkupNode>();
                        foreach (MarkupNode child in branch.Children) children.Add(ResolveNode(child));
                        branches.Add(new MarkupBranch(condition, children, branch.Line));
                    }
                    return new MarkupIf(branches, ifNode.Line);
                }
                case MarkupForEach forEach:
                {
                    var children = new List<MarkupNode>();
                    foreach (MarkupNode child in forEach.Children) children.Add(ResolveNode(child));
                    return new MarkupForEach(forEach.VarName, ReplaceMarkers(forEach.CollectionExpr), children, forEach.Line);
                }
                default:
                    return node;
            }
        }

        private string ReplaceMarkers(string value)
        {
            if (value.Length == 0 || value.IndexOf("__AWA2WX_", StringComparison.Ordinal) < 0) return value;
            string result = value;
            foreach (var pair in _replacements)
            {
                if (result.Contains(pair.Key, StringComparison.Ordinal))
                {
                    result = result.Replace(pair.Key, pair.Value, StringComparison.Ordinal);
                }
            }
            return result;
        }

        private string FormatBinderParams(BinderPlan binder)
        {
            var parts = new List<string>();
            foreach (BinderParam param in binder.Params)
            {
                LoopScope loop = param.Loop;
                if (loop.Kind != LoopKind.While)
                {
                    parts.Add(loop.ElementTypeText + " " + loop.VarName);
                }
                foreach (LocalBinding local in param.Locals)
                {
                    parts.Add(local.TypeText + " " + local.Name);
                }
            }
            return string.Join(", ", parts);
        }

        private string? BinderGuard(string text)
        {
            var guards = new List<string>();
            foreach (BinderPlan binder in _binders)
            {
                if (text.Contains(binder.AccessorName + "(", StringComparison.Ordinal)
                    || text.Contains(binder.MatchName + "(", StringComparison.Ordinal))
                {
                    guards.Add(BinderCall(binder, match: true, targetLoop: null));
                }
            }
            return guards.Count == 0 ? null : string.Join(" && ", guards);
        }

        private string? BuildGuardSource(List<GuardTerm> guards, LoopScope? targetLoop)
        {
            if (guards.Count == 0) return null;
            var parts = new List<string>();
            foreach (GuardTerm term in guards)
            {
                string condition = term.Condition.GuardEmitRaw ?? term.Condition.EmitRaw;
                if (targetLoop != null && term.Condition.Loop == targetLoop && term.Condition.VisibleLoopLocals.Count > 0)
                {
                    condition = RewriteLoopLocalsForItem(condition, term.Condition.VisibleLoopLocals, term.Condition.Line);
                }
                parts.Add(term.Positive ? $"({condition})" : $"!({condition})");
            }
            return string.Join(" && ", parts);
        }

        private string RewriteLoopLocalsForItem(string expressionText, List<LocalBinding> locals, int line)
        {
            ExpressionSyntax syntax = ParseExpression(expressionText, line);
            var map = locals.Where(l => l.Loop != null).GroupBy(l => l.Name, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => $"__item.{g.First().FieldName}", StringComparer.Ordinal);
            var rewriter = new ScopeIdentifierRewriter(name => map.TryGetValue(name, out string? replacement) ? replacement : null, excluded: null);
            return rewriter.Visit(syntax)?.ToString() ?? expressionText;
        }

        private static IEnumerable<LoopScope> Ancestors(LoopScope loop)
        {
            return loop.Chain().Where(l => !ReferenceEquals(l, loop));
        }

        private string FormatSourceParams(LoopScope loop)
        {
            var parts = new List<string>();
            foreach (LoopScope ancestor in Ancestors(loop))
            {
                if (ancestor.Kind != LoopKind.While)
                {
                    parts.Add(ancestor.ElementTypeText + " " + ancestor.VarName);
                }
                foreach (LocalBinding local in ancestor.Locals)
                {
                    parts.Add(local.TypeText + " " + local.Name);
                }
            }
            if (loop.Parent != null)
            {
                parts.Add(loop.Parent.WrapperClassName + " __parent");
            }
            return string.Join(", ", parts);
        }

        private string ChildLoopCallArgs(LoopScope child)
        {
            LoopScope host = child.Parent!;
            List<LoopScope> chain = child.Chain().Where(l => !ReferenceEquals(l, child)).ToList();
            int hostIndex = chain.Count - 1;
            var args = new List<string>();
            for (int k = 0; k < chain.Count; k++)
            {
                LoopScope ancestor = chain[k];
                int distance = hostIndex - k;
                string prefix = distance == 0 ? string.Empty : string.Join(".", Enumerable.Repeat("__parent", distance));
                if (ancestor.Kind != LoopKind.While)
                {
                    args.Add(prefix.Length == 0 ? "__src" : prefix + ".__src");
                }
                foreach (LocalBinding local in ancestor.Locals)
                {
                    args.Add(prefix.Length == 0 ? local.FieldName : prefix + "." + local.FieldName);
                }
            }
            args.Add("this");
            return string.Join(", ", args);
        }

        private string LoopSourceMethodName(LoopScope loop) => $"__loopSrc_{loop.Id}";

        private string? BuildGeneratedSource()
        {
            List<TemplateExpr> topGetters = _exprs.Where(e => e.TopPropertyName != null).ToList();
            List<EventPlan> wrapperEvents = _events.Where(e => e.Kind == EventKind.Wrapper).ToList();
            List<BinderPlan> topBinders = _binders.Where(b => b.Loop == null).ToList();
            List<BlockPlan> topBlocks = _blocks.Where(b => b.Loop == null).ToList();
            if (topGetters.Count == 0 && _loops.Count == 0 && wrapperEvents.Count == 0 && _binders.Count == 0 && _blocks.Count == 0)
            {
                return null;
            }

            string componentType = "global::" + (_ns.Length > 0 ? _ns + "." + _className : _className);
            var sb = new StringBuilder();
            sb.Append("// Generated by awa2wx from ").Append(_pathDisplay).AppendLine(" — C# template lowering (do not edit).");
            foreach (string usingLine in _usings) sb.Append("using ").Append(usingLine).AppendLine(";");
            sb.AppendLine();
            sb.Append("namespace ").Append(_ns).AppendLine(";");
            sb.AppendLine();
            sb.Append("public partial class ").Append(_className).AppendLine();
            sb.AppendLine("{");

            foreach (LoopScope loop in _loops)
            {
                sb.Append("    private sealed class ").Append(loop.WrapperClassName).AppendLine();
                sb.AppendLine("    {");
                sb.Append("        internal ").Append(componentType).AppendLine(" __owner;");
                if (loop.Parent != null)
                {
                    sb.Append("        internal ").Append(loop.Parent.WrapperClassName).AppendLine(" __parent;");
                }
                sb.Append("        internal ").Append(loop.ElementTypeText).AppendLine(" __src;");
                foreach (LocalBinding local in loop.Locals)
                {
                    sb.Append("        internal ").Append(local.TypeText).Append(' ').Append(local.FieldName).AppendLine(";");
                }
                var computedProps = loop.WrapperProps.Where(p => !p.IsPassthroughMember).ToList();
                foreach (WrapperProp prop in computedProps)
                {
                    sb.Append("        internal object ").Append(WrapperFieldName(prop)).AppendLine(";");
                }
                foreach (WrapperProp prop in loop.WrapperProps)
                {
                    if (prop.IsPassthroughMember)
                    {
                        sb.Append("        public object ").Append(prop.Name).Append(" => __src.").Append(prop.Name).AppendLine(";");
                    }
                    else
                    {
                        sb.Append("        public object ").Append(prop.Name).Append(" => ").Append(WrapperFieldName(prop)).AppendLine(";");
                    }
                }
                foreach (LoopScope child in loop.Children)
                {
                    sb.Append("        public object ").Append(child.LoopPropertyName).AppendLine();
                    sb.AppendLine("        {");
                    sb.AppendLine("            get");
                    sb.AppendLine("            {");
                    sb.Append("                return __owner.").Append(LoopSourceMethodName(child)).Append('(')
                        .Append(ChildLoopCallArgs(child)).AppendLine(");");
                    sb.AppendLine("            }");
                    sb.AppendLine("        }");
                }
                sb.AppendLine("    }");
                sb.AppendLine();
            }

            foreach (LoopScope loop in _loops)
            {
                sb.Append("    private List<").Append(loop.WrapperClassName).Append("> ")
                    .Append(LoopSourceMethodName(loop)).Append('(').Append(FormatSourceParams(loop)).AppendLine(")");
                sb.AppendLine("    {");
                sb.Append("        var __awa2wxItems = new List<").Append(loop.WrapperClassName).AppendLine(">();");
                string parentInit = loop.Parent != null ? ", __parent = __parent" : string.Empty;
                if (loop.Kind == LoopKind.ForEach)
                {
                    AppendLineDirective(sb, loop.Line);
                    sb.Append("        foreach (var ").Append(loop.VarName).Append(" in ").Append(loop.CollectionEmitRaw).AppendLine(")");
                    sb.AppendLine("        #line hidden");
                    sb.AppendLine("        {");
                    sb.Append("            var __item = new ").Append(loop.WrapperClassName)
                        .Append(" { __owner = this").Append(parentInit).Append(", __src = ").Append(loop.VarName).AppendLine(" };");
                    EmitLoopSteps(sb, loop);
                    sb.AppendLine("            __awa2wxItems.Add(__item);");
                    sb.AppendLine("        }");
                }
                else if (loop.Kind == LoopKind.For)
                {
                    AppendLineDirective(sb, loop.Line);
                    sb.Append("        for (").Append(loop.ElementTypeText).Append(' ').Append(loop.VarName).Append(" = ")
                        .Append(loop.ForInitEmitRaw).Append("; ").Append(loop.ForConditionEmitRaw).Append("; ")
                        .Append(loop.ForIncrementorEmitRaw).AppendLine(")");
                    sb.AppendLine("        #line hidden");
                    sb.AppendLine("        {");
                    sb.Append("            var __item = new ").Append(loop.WrapperClassName)
                        .Append(" { __owner = this").Append(parentInit).Append(", __src = ").Append(loop.VarName).AppendLine(" };");
                    EmitLoopSteps(sb, loop);
                    sb.AppendLine("            __awa2wxItems.Add(__item);");
                    sb.AppendLine("        }");
                }
                else
                {
                    sb.AppendLine("        var __guard = 0;");
                    AppendLineDirective(sb, loop.Line);
                    sb.Append("        while (").Append(loop.ForConditionEmitRaw).AppendLine(")");
                    sb.AppendLine("        {");
                    sb.AppendLine("            if (++__guard > 1000)");
                    sb.AppendLine("            {");
                    sb.Append("                throw new System.InvalidOperationException(\"@while loop exceeded the maximum of 1000 iterations at markup line ")
                        .Append(loop.Line).AppendLine(".\");");
                    sb.AppendLine("            }");
                    sb.AppendLine("        #line hidden");
                    sb.Append("            var __item = new ").Append(loop.WrapperClassName)
                        .Append(" { __owner = this").Append(parentInit).AppendLine(", __src = __guard - 1 };");
                    EmitLoopSteps(sb, loop);
                    sb.AppendLine("            __awa2wxItems.Add(__item);");
                    sb.AppendLine("        }");
                }
                sb.AppendLine("        return __awa2wxItems;");
                sb.AppendLine("    }");
                sb.AppendLine();
            }

            foreach (LoopScope loop in _loops.Where(l => l.Parent == null))
            {
                sb.Append("    public object ").Append(loop.LoopPropertyName).Append(" => ").Append(LoopSourceMethodName(loop)).AppendLine("();");
                sb.AppendLine();
            }

            foreach (BinderPlan binder in topBinders)
            {
                AppendLineDirective(sb, binder.Line);
                sb.Append("    private bool __tpl_ready_").Append(binder.Id).AppendLine(";");
                sb.Append("    private bool __tpl_ok_").Append(binder.Id).AppendLine(";");
                sb.Append("    private ").Append(binder.TypeText).Append(" __tpl_val_").Append(binder.Id).AppendLine(";");
                sb.Append("    private void __tpl_eval_").Append(binder.Id).AppendLine("()");
                sb.AppendLine("    {");
                sb.Append("        if (__tpl_ready_").Append(binder.Id).Append(") return;").AppendLine();
                sb.Append("        __tpl_ready_").Append(binder.Id).AppendLine(" = true;");
                sb.Append("        var __v = ").Append(binder.SourceExpr).AppendLine(";");
                string pattern = binder.StrippedPattern + " __b";
                sb.Append("        if (__v switch { ").Append(pattern).AppendLine(" => true, _ => false })");
                sb.AppendLine("        {");
                sb.Append("            __tpl_ok_").Append(binder.Id).AppendLine(" = true;");
                sb.Append("            __tpl_val_").Append(binder.Id).Append(" = __v switch { ").Append(pattern).AppendLine(" => __b, _ => default };");
                sb.AppendLine("        }");
                sb.AppendLine("        else");
                sb.AppendLine("        {");
                sb.Append("            __tpl_ok_").Append(binder.Id).AppendLine(" = false;");
                sb.Append("            __tpl_val_").Append(binder.Id).AppendLine(" = default;");
                sb.AppendLine("        }");
                sb.AppendLine("    }");
                sb.Append("    private bool ").Append(binder.MatchName).AppendLine("()");
                sb.AppendLine("    {");
                sb.Append("        __tpl_eval_").Append(binder.Id).AppendLine("();");
                sb.Append("        return __tpl_ok_").Append(binder.Id).AppendLine(";");
                sb.AppendLine("    }");
                sb.Append("    private ").Append(binder.TypeText).Append(' ').Append(binder.AccessorName).AppendLine("()");
                sb.AppendLine("    {");
                sb.Append("        __tpl_eval_").Append(binder.Id).AppendLine("();");
                sb.Append("        return __tpl_val_").Append(binder.Id).AppendLine(";");
                sb.AppendLine("    }");
                sb.AppendLine("#line hidden");
                sb.AppendLine();
            }

            foreach (BinderPlan binder in _binders.Where(b => b.Loop != null))
            {
                string pattern = binder.StrippedPattern + " __b";
                string parameters = FormatBinderParams(binder);
                AppendLineDirective(sb, binder.Line);
                sb.Append("    private ").Append(binder.TypeText).Append(' ').Append(binder.AccessorName)
                    .Append('(').Append(parameters).AppendLine(")");
                sb.AppendLine("    {");
                sb.Append("        var __v = ").Append(binder.SourceExpr).AppendLine(";");
                sb.Append("        return __v switch { ").Append(pattern).Append(" => __b, _ => default };").AppendLine();
                sb.AppendLine("    }");
                sb.AppendLine("#line hidden");
                sb.AppendLine();

                AppendLineDirective(sb, binder.Line);
                sb.Append("    private bool ").Append(binder.MatchName).Append('(').Append(parameters).AppendLine(")");
                sb.AppendLine("    {");
                sb.Append("        var __v = ").Append(binder.SourceExpr).AppendLine(";");
                sb.Append("        return __v switch { ").Append(pattern).Append(" => true, _ => false };").AppendLine();
                sb.AppendLine("    }");
                sb.AppendLine("#line hidden");
                sb.AppendLine();
            }

            foreach (BlockPlan block in topBlocks)
            {
                foreach (LocalBinding local in block.Locals)
                {
                    AppendLineDirective(sb, block.Line);
                    sb.Append("    private ").Append(local.TypeText).Append(' ').Append(local.FieldName).AppendLine(" = default;");
                    sb.AppendLine("#line hidden");
                }
            }
            if (topBlocks.Count > 0) sb.AppendLine();

            if (topBlocks.Count > 0 || topBinders.Count > 0)
            {
                sb.AppendLine("    internal void __tplRefresh()");
                sb.AppendLine("    {");
                foreach (BinderPlan binder in topBinders)
                {
                    sb.Append("        __tpl_ready_").Append(binder.Id).AppendLine(" = false;");
                }
                foreach (BlockPlan block in topBlocks)
                {
                    var guardParts = new List<string>();
                    string? branchGuard = BuildGuardSource(block.Guards, targetLoop: null);
                    if (branchGuard != null) guardParts.Add(branchGuard);
                    foreach (string statement in block.EmitStatements)
                    {
                        string? statementGuard = BinderGuard(statement);
                        if (statementGuard != null && !guardParts.Contains(statementGuard)) guardParts.Add(statementGuard);
                    }
                    string? guard = guardParts.Count == 0 ? null : string.Join(" && ", guardParts);
                    AppendLineDirective(sb, block.Line);
                    if (guard != null)
                    {
                        sb.Append("        if (").Append(guard).AppendLine(")");
                        sb.AppendLine("        {");
                        foreach (string statement in block.EmitStatements)
                        {
                            sb.Append("            ").Append(statement).AppendLine();
                        }
                        sb.AppendLine("        }");
                        if (block.Locals.Count > 0)
                        {
                            sb.AppendLine("        else");
                            sb.AppendLine("        {");
                            foreach (LocalBinding local in block.Locals)
                            {
                                sb.Append("            ").Append(local.FieldName).AppendLine(" = default;");
                            }
                            sb.AppendLine("        }");
                        }
                    }
                    else
                    {
                        foreach (string statement in block.EmitStatements)
                        {
                            sb.Append("        ").Append(statement).AppendLine();
                        }
                    }
                    sb.AppendLine("#line hidden");
                }
                sb.AppendLine("    }");
                sb.AppendLine();
            }

            foreach (TemplateExpr expr in topGetters)
            {
                var guards = new List<string>();
                string? branchGuard = BuildGuardSource(expr.Guards, targetLoop: null);
                if (branchGuard != null) guards.Add(branchGuard);
                string? binderGuard = BinderGuard(expr.EmitRaw);
                if (binderGuard != null && !guards.Contains(binderGuard)) guards.Add(binderGuard);
                string body = expr.EmitRaw;
                if (guards.Count > 0)
                {
                    string guard = string.Join(" && ", guards.Select(g => $"({g})"));
                    body = expr.Kind == ExprKind.TopCondition
                        ? $"({guard}) && ({expr.EmitRaw})"
                        : $"({guard}) ? (object)({expr.EmitRaw}) : null";
                }
                AppendLineDirective(sb, expr.Line);
                sb.Append("    public object ").Append(expr.TopPropertyName).Append(" => ").Append(body).AppendLine(";");
                sb.AppendLine("#line hidden");
            }
            if (topGetters.Count > 0) sb.AppendLine();

            foreach (EventPlan evt in wrapperEvents)
            {
                var paramParts = new List<string>();
                if (evt.HasInputParam)
                {
                    paramParts.Add("AwAUI.InputEvent " + evt.InputParamName);
                }
                for (int i = 0; i < evt.Args.Count && evt.EmitDispatchHandler; i++)
                {
                    EventArg arg = evt.Args[i];
                    string type = arg.Expr?.ResolvedType != null ? TypeDisplay(arg.Expr.ResolvedType) : "object";
                    paramParts.Add(type + " __p" + i);
                }
                string parameters = string.Join(", ", paramParts);
                AppendLineDirective(sb, evt.Line);
                string returnType = evt.IsAsync ? "async System.Threading.Tasks.Task" : "void";
                sb.Append("    public ").Append(returnType).Append(' ').Append(evt.WrapperName)
                    .Append('(').Append(parameters).AppendLine(")");
                sb.AppendLine("    {");
                if (evt.IsBlockBody)
                {
                    sb.Append("        ").AppendLine(evt.EffectiveBody);
                }
                else
                {
                    string statement = evt.EffectiveBody;
                    if (evt.IsAsync && !evt.AwaitAlreadyPresent)
                    {
                        statement = "await " + statement;
                    }
                    sb.Append("        ").Append(statement).AppendLine(";");
                }
                sb.AppendLine("    }");
                sb.AppendLine("#line hidden");
            }

            sb.AppendLine("}");
            sb.AppendLine("#line default");
            return sb.ToString();
        }

        private static string WrapperFieldName(WrapperProp prop) => "__f_" + prop.Name;

        private void EmitLoopSteps(StringBuilder sb, LoopScope loop)
        {
            foreach (LoopStep step in loop.Steps)
            {
                if (step.Expr != null)
                {
                    TemplateExpr expr = step.Expr;
                    WrapperProp? prop = expr.WrapperProp;
                    if (prop == null || prop.IsPassthroughMember) continue;
                    string field = "__item." + WrapperFieldName(prop);
                    string? guard = BuildGuardSource(expr.Guards, loop);
                    string assignment = field + " = " + expr.EmitRaw + ";";
                    if (guard == null)
                    {
                        sb.Append("            ").Append(assignment).AppendLine();
                    }
                    else
                    {
                        sb.Append("            if (").Append(guard).AppendLine(")");
                        sb.AppendLine("            {");
                        sb.Append("                ").Append(assignment).AppendLine();
                        sb.AppendLine("            }");
                        sb.AppendLine("            else");
                        sb.AppendLine("            {");
                        sb.Append("                ").Append(field).AppendLine(" = null;");
                        sb.AppendLine("            }");
                    }
                    continue;
                }
                BlockPlan block = step.Block!;
                string? blockGuard = BuildGuardSource(block.Guards, loop);
                if (blockGuard == null)
                {
                    foreach (string statement in block.EmitStatements)
                    {
                        sb.Append("            ").Append(statement).AppendLine();
                    }
                }
                else
                {
                    sb.Append("            if (").Append(blockGuard).AppendLine(")");
                    sb.AppendLine("            {");
                    foreach (string statement in block.EmitStatements)
                    {
                        sb.Append("                ").Append(statement).AppendLine();
                    }
                    sb.AppendLine("            }");
                    if (block.Locals.Count > 0)
                    {
                        sb.AppendLine("            else");
                        sb.AppendLine("            {");
                        foreach (LocalBinding local in block.Locals)
                        {
                            sb.Append("                __item.").Append(local.FieldName).AppendLine(" = default;");
                        }
                        sb.AppendLine("            }");
                    }
                }
            }
        }

        private static bool IsIdentifierReference(IdentifierNameSyntax node)
        {
            SyntaxNode? parent = node.Parent;
            if (parent is MemberAccessExpressionSyntax member && member.Name == node) return false;
            if (parent is QualifiedNameSyntax qualified && qualified.Right == node) return false;
            if (parent is NameColonSyntax nameColon && nameColon.Name == node) return false;
            if (parent is NameEqualsSyntax nameEquals && nameEquals.Name == node) return false;
            if (parent is AnonymousObjectMemberDeclaratorSyntax anonymous && anonymous.NameEquals?.Name == node) return false;
            if (parent is MemberBindingExpressionSyntax) return false;
            if (parent is AssignmentExpressionSyntax assignment)
            {
                if (assignment.Left == node && assignment.Parent is InitializerExpressionSyntax) return false;
                if (assignment.Left == node && assignment.Parent is AnonymousObjectMemberDeclaratorSyntax) return false;
            }
            return true;
        }

        private sealed class ScopeIdentifierRewriter : CSharpSyntaxRewriter
        {
            private readonly Func<string, string?> _lookup;
            private readonly HashSet<string>? _excluded;

            public ScopeIdentifierRewriter(Func<string, string?> lookup, HashSet<string>? excluded)
            {
                _lookup = lookup;
                _excluded = excluded;
            }

            public override SyntaxNode? VisitIdentifierName(IdentifierNameSyntax node)
            {
                if (IsIdentifierReference(node))
                {
                    string name = node.Identifier.Text;
                    if (_excluded == null || !_excluded.Contains(name))
                    {
                        string? replacement = _lookup(name);
                        if (replacement != null)
                        {
                            return SyntaxFactory.ParseExpression(replacement).WithTriviaFrom(node);
                        }
                    }
                }
                return base.VisitIdentifierName(node);
            }
        }

        private sealed class ConditionBinderRewriter : CSharpSyntaxRewriter
        {
            private readonly Dictionary<PatternSyntax, BinderPlan> _patternMap;
            private readonly Func<string, string?> _lookup;
            private readonly HashSet<string>? _excluded;

            public ConditionBinderRewriter(Dictionary<PatternSyntax, BinderPlan> patternMap, Func<string, string?> lookup, HashSet<string>? excluded)
            {
                _patternMap = patternMap;
                _lookup = lookup;
                _excluded = excluded;
            }

            public override SyntaxNode? VisitIsPatternExpression(IsPatternExpressionSyntax node)
            {
                if (_patternMap.TryGetValue(node.Pattern, out BinderPlan? binder))
                {
                    return SyntaxFactory.ParseExpression(MatchToken(binder)).WithTriviaFrom(node);
                }
                ExpressionSyntax? visitedExpression = Visit(node.Expression) as ExpressionSyntax;
                PatternSyntax? visitedPattern = Visit(node.Pattern) as PatternSyntax;
                return node.WithExpression(visitedExpression ?? node.Expression)
                    .WithPattern(visitedPattern ?? node.Pattern);
            }

            public override SyntaxNode? VisitIdentifierName(IdentifierNameSyntax node)
            {
                if (IsIdentifierReference(node))
                {
                    string name = node.Identifier.Text;
                    if (_excluded == null || !_excluded.Contains(name))
                    {
                        string? replacement = _lookup(name);
                        if (replacement != null)
                        {
                            return SyntaxFactory.ParseExpression(replacement).WithTriviaFrom(node);
                        }
                    }
                }
                return base.VisitIdentifierName(node);
            }
        }

        private sealed class LexicalScope
        {
            private readonly LexicalScope? _parent;
            private readonly Dictionary<string, ScopeBinding> _names = new(StringComparer.Ordinal);

            public LexicalScope(LexicalScope? parent)
            {
                _parent = parent;
            }

            public bool HasBindings => _names.Count > 0 || (_parent?.HasBindings ?? false);

            public LexicalScope Child() => new(this);

            public void BindField(string name, string fieldName)
            {
                _names[name] = new ScopeBinding(name, ScopeBindingKind.OwnerField, fieldName, null, null);
            }

            public void BindBinder(BinderPlan binder)
            {
                _names[binder.Name] = new ScopeBinding(binder.Name, ScopeBindingKind.Binder, null, binder, null);
            }

            public void BindLoopLocal(string name, LoopScope loop, string fieldName)
            {
                _names[name] = new ScopeBinding(name, ScopeBindingKind.LoopLocal, fieldName, null, loop);
            }

            public void BindLoopVariable(string name, LoopScope loop)
            {
                _names[name] = new ScopeBinding(name, ScopeBindingKind.LoopVariable, null, null, loop);
            }

            public bool TryLookup(string name, out ScopeBinding? binding)
            {
                if (_names.TryGetValue(name, out ScopeBinding? value))
                {
                    binding = value;
                    return true;
                }
                if (_parent != null) return _parent.TryLookup(name, out binding);
                binding = null;
                return false;
            }

            public bool ContainsName(string name)
            {
                if (_names.ContainsKey(name)) return true;
                return _parent?.ContainsName(name) ?? false;
            }

            public List<LocalBinding> VisibleLoopLocals(LoopScope loop)
            {
                var result = new List<LocalBinding>();
                var seen = new HashSet<string>(StringComparer.Ordinal);
                void Collect(LexicalScope? scope)
                {
                    if (scope == null) return;
                    Collect(scope._parent);
                    foreach (ScopeBinding binding in scope._names.Values)
                    {
                        if (binding.Kind == ScopeBindingKind.LoopLocal && ReferenceEquals(binding.Loop, loop) && seen.Add(binding.Name))
                        {
                            result.Add(new LocalBinding
                            {
                                Name = binding.Name,
                                FieldName = binding.FieldName!,
                                Loop = loop,
                            });
                        }
                    }
                }
                Collect(this);
                return result;
            }
        }

        private enum ScopeBindingKind
        {
            OwnerField,
            Binder,
            LoopLocal,
            LoopVariable,
        }

        private sealed record ScopeBinding(string Name, ScopeBindingKind Kind, string? FieldName, BinderPlan? Binder, LoopScope? Loop);
    }

    private enum LoopKind
    {
        ForEach,
        For,
        While,
    }

    private enum ExprKind
    {
        TopValue,
        TopCondition,
        LoopValue,
        LoopCondition,
        LoopKey,
    }

    private enum EventKind
    {
        Dispatch,
        Wrapper,
    }

    private sealed class TemplateExpr
    {
        public int Id;
        public ExprKind Kind;
        public string Raw = string.Empty;
        public string ProbeRaw = string.Empty;
        public string EmitRaw = string.Empty;
        public string? GuardEmitRaw;
        public int Line;
        public int ProbeOffset = -1;
        public LoopScope? Loop;
        public string Marker = string.Empty;
        public string ProbeVar = string.Empty;
        public bool SkipProbe = false;
        public ExpressionSyntax? ProbeNode;
        public SemanticModel? ProbeModel;
        public ITypeSymbol? ResolvedType;
        public bool KeepSimple;
        public string? Resolved;
        public string? TopPropertyName;
        public WrapperProp? WrapperProp;
        public List<GuardTerm> Guards = new();
        public List<LocalBinding> VisibleLoopLocals = new();
    }

    private sealed class LoopScope
    {
        public int Id;
        public LoopKind Kind;
        public LoopScope? Parent;
        public string VarName = string.Empty;
        public int Line;
        public string CollectionProbeRaw = string.Empty;
        public string CollectionEmitRaw = string.Empty;
        public string CollectionProbeVar = string.Empty;
        public string LoopVarProbeVar = string.Empty;
        public string CollectionTypeText = "object";
        public string ForInitEmitRaw = string.Empty;
        public string ForConditionEmitRaw = string.Empty;
        public string ForIncrementorEmitRaw = string.Empty;
        public List<LoopScope> Children { get; } = new();
        public List<TemplateExpr> Exprs { get; } = new();
        public string ElementTypeText = "object";
        public ISymbol? VarSymbol;
        public List<WrapperProp> WrapperProps { get; } = new();
        public Dictionary<string, WrapperProp> MemberProps { get; } = new(StringComparer.Ordinal);
        public List<LocalBinding> Locals { get; } = new();
        public List<LoopStep> Steps { get; } = new();
        public string WrapperClassName => $"__Loop{Id}Item";
        public string LoopPropertyName => $"__loop_{Id}";
        public string WxmlCollectionExpr => Parent == null ? LoopPropertyName : $"{Parent.VarName}.{LoopPropertyName}";

        public IEnumerable<LoopScope> Chain()
        {
            var chain = new List<LoopScope>();
            for (LoopScope? current = this; current != null; current = current.Parent)
            {
                chain.Insert(0, current);
            }
            return chain;
        }
    }

    private sealed class WrapperProp
    {
        public string Name = string.Empty;
        public TemplateExpr? Expr;
        public string Raw = string.Empty;
        public int Line;
        public bool IsPassthroughMember;
    }

    private sealed class LoopStep
    {
        public TemplateExpr? Expr;
        public BlockPlan? Block;

        public static LoopStep ForExpr(TemplateExpr expr) => new() { Expr = expr };
        public static LoopStep ForBlock(BlockPlan block) => new() { Block = block };
    }

    private sealed class BinderPlan
    {
        public int Id;
        public string Name = string.Empty;
        public int Line;
        public LoopScope? Loop;
        public IsPatternExpressionSyntax OriginalIsExpression = null!;
        public string StrippedPattern = string.Empty;
        public string SourceExpr = string.Empty;
        public string TypeText = "object";
        public List<BinderParam> Params = new();
        public string AccessorName => $"__tpl_bind_{Id}";
        public string MatchName => $"__tpl_match_{Id}";
        public string ProbeVar => $"__bind{Id}";
    }

    private sealed record BinderParam(LoopScope Loop, List<LocalBinding> Locals);

    private sealed class BlockPlan
    {
        public int Id;
        public int Line;
        public string RawCode = string.Empty;
        public int ProbeOffset;
        public int ProbeLength;
        public LoopScope? Loop;
        public List<GuardTerm> Guards = new();
        public List<LocalBinding> Locals { get; } = new();
        public List<string> EmitStatements { get; } = new();
    }

    private sealed class LocalBinding
    {
        public string Name = string.Empty;
        public string FieldName = string.Empty;
        public string TypeText = "object";
        public BlockPlan Block = null!;
        public LoopScope? Loop;
    }

    private sealed class EventPlan
    {
        public int Id;
        public int Line;
        public EventKind Kind;
        public string? Marker;
        public string MethodName = string.Empty;
        public List<EventArg> Args { get; } = new();
        public string ProbeBody = string.Empty;
        public string EffectiveBody = string.Empty;
        public bool HasInputParam;
        public string? InputParamName;
        public bool IsBlockBody;
        public bool IsAsync;
        public bool AsyncKeyword;
        public bool AwaitAlreadyPresent;
        public bool EmitDispatchHandler;
        public string? FinalHandler;
        public string WrapperName => $"__evt_{Id}";
    }

    private sealed class EventArg
    {
        public TemplateExpr? Expr;
        public string? Literal;
    }

    private sealed record GuardTerm(TemplateExpr Condition, bool Positive);

    private sealed record ConditionPlan(TemplateExpr Expr, List<BinderPlan> Binders);

    private readonly record struct RawSegment(bool IsExpr, string Text);

    private static List<RawSegment> ScanRaw(string raw, int line)
    {
        var segments = new List<RawSegment>();
        var literal = new StringBuilder();
        int i = 0;
        while (i < raw.Length)
        {
            char c = raw[i];
            if (c == '@' && i + 1 < raw.Length)
            {
                char next = raw[i + 1];
                if (next == '{')
                {
                    throw new CompileException($"Inline '@{{ ... }}' statement blocks must start at markup level, not inside attribute/text values (line {line}).");
                }
                if (next == '(')
                {
                    int end = FindMatchingParen(raw, i + 1);
                    if (end < 0)
                    {
                        throw new CompileException($"Unterminated '@(' expression at line {line}: '{raw}'.");
                    }
                    if (literal.Length > 0)
                    {
                        segments.Add(new RawSegment(false, literal.ToString()));
                        literal.Clear();
                    }
                    segments.Add(new RawSegment(true, raw.Substring(i + 2, end - i - 2)));
                    i = end + 1;
                    continue;
                }
                if (char.IsLetter(next) || next == '_')
                {
                    int j = i + 1;
                    ConsumeIdentifier(raw, ref j);
                    while (j < raw.Length)
                    {
                        if (raw[j] == '.' && j + 1 < raw.Length && (char.IsLetter(raw[j + 1]) || raw[j + 1] == '_'))
                        {
                            j++;
                            ConsumeIdentifier(raw, ref j);
                            continue;
                        }
                        if (raw[j] == '?' && j + 1 < raw.Length && raw[j + 1] == '.' && j + 2 < raw.Length && (char.IsLetter(raw[j + 2]) || raw[j + 2] == '_'))
                        {
                            j += 2;
                            ConsumeIdentifier(raw, ref j);
                            continue;
                        }
                        if (raw[j] == '(')
                        {
                            int end = FindMatchingParen(raw, j);
                            if (end < 0)
                            {
                                throw new CompileException($"Unterminated method call in template expression at line {line}: '{raw}'.");
                            }
                            j = end + 1;
                            continue;
                        }
                        break;
                    }
                    if (literal.Length > 0)
                    {
                        segments.Add(new RawSegment(false, literal.ToString()));
                        literal.Clear();
                    }
                    segments.Add(new RawSegment(true, raw.Substring(i + 1, j - i - 1)));
                    i = j;
                    continue;
                }
            }
            literal.Append(c);
            i++;
        }
        if (literal.Length > 0) segments.Add(new RawSegment(false, literal.ToString()));
        return segments;
    }

    private static void ConsumeIdentifier(string text, ref int index)
    {
        while (index < text.Length && (char.IsLetterOrDigit(text[index]) || text[index] == '_')) index++;
    }

    private static int FindMatchingParen(string text, int openIndex)
    {
        int depth = 0;
        int i = openIndex;
        while (i < text.Length)
        {
            char c = text[i];
            if (c == '"')
            {
                i = SkipString(text, i);
                continue;
            }
            if (c == '@' && i + 1 < text.Length && text[i + 1] == '"')
            {
                i += 2;
                while (i < text.Length)
                {
                    if (text[i] == '"')
                    {
                        if (i + 1 < text.Length && text[i + 1] == '"') { i += 2; continue; }
                        i++;
                        break;
                    }
                    i++;
                }
                continue;
            }
            if (c == '\'')
            {
                i++;
                while (i < text.Length)
                {
                    if (text[i] == '\\') { i += 2; continue; }
                    if (text[i] == '\'') { i++; break; }
                    i++;
                }
                continue;
            }
            if (c == '(') depth++;
            else if (c == ')')
            {
                depth--;
                if (depth == 0) return i;
            }
            i++;
        }
        return -1;
    }

    private static int SkipString(string text, int quoteIndex)
    {
        int i = quoteIndex + 1;
        while (i < text.Length)
        {
            if (text[i] == '\\') { i += 2; continue; }
            if (text[i] == '"') return i + 1;
            i++;
        }
        return i;
    }
}
