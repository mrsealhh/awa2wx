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
/// Lowers real C# template expressions, loop item wrappers and lambda events in an <c>.awaui</c>
/// document into generated C# partial-class members plus WXML-safe expressions.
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

    private static readonly HashSet<string> InputLikeEvents = new(StringComparer.Ordinal)
    {
        "input", "change", "confirm", "blur", "focus",
    };

    public static TemplateLoweringResult Lower(
        AwauiDocument document,
        string componentFullName,
        string markupRelativePath,
        IReadOnlyList<CSharpSourceFile> baseSources,
        IEnumerable<string>? projectUsings = null)
    {
        var lowerer = new PageLowerer(document, componentFullName, markupRelativePath, baseSources, projectUsings);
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

        private readonly List<TemplateExpr> _exprs = new();
        private readonly List<LoopScope> _loops = new();
        private readonly List<BinderPlan> _binders = new();
        private readonly List<EventPlan> _events = new();
        private readonly List<BlockPlan> _blocks = new();
        private readonly List<MarkupNode> _loweredNodes = new();
        private readonly StringBuilder _probeMain = new();

        private int _nextId;
        private int _processedEventCount;
        private int _probeMainSourceOffset;
        private Dictionary<string, string> _replacements = new(StringComparer.Ordinal);

        public PageLowerer(
            AwauiDocument document,
            string componentFullName,
            string markupRelativePath,
            IReadOnlyList<CSharpSourceFile> baseSources,
            IEnumerable<string>? projectUsings)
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
                        if (element.Tag == "Chart" && attr.Name.StartsWith("@", StringComparison.Ordinal))
                        {
                            if (attr.Name != "@ontap")
                            {
                                throw Error(element.Line, $"Unsupported Chart attribute '{attr.Name}'. Supported: Data, Height, Kind, ShowLegend, @ontap.");
                            }
                            if (!SimpleIdentifierRegex.IsMatch(attr.Value.Trim()))
                            {
                                throw Error(element.Line, $"Unsupported event expression '@ontap=\"{attr.Value}\"'. <Chart> @ontap supports a method name only; move arguments or lambdas into a component method.");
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
                {
                    var branches = new List<MarkupBranch>();
                    for (int i = 0; i < ifNode.Branches.Count; i++)
                    {
                        MarkupBranch branch = ifNode.Branches[i];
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

                        LexicalScope branchScope = scope.Child();
                        if (condition != null)
                        {
                            condition.Expr.ProbeOffset = _probeMain.Length;
                            _probeMain.Append(condition.Expr.ProbeRaw).Append(")\n{\n");
                            foreach (BinderPlan binder in condition.Binders)
                            {
                                _probeMain.Append("var ").Append(binder.ProbeVar).Append(" = ").Append(binder.Name).Append(";\n");
                                branchScope.Bind(binder.Name, binder.AccessorCall);
                            }
                            _probeMain.AppendLine("#line hidden");
                        }
                        else
                        {
                            _probeMain.Append("\n{\n");
                        }

                        var children = new List<MarkupNode>();
                        WalkNodes(branch.Children, loop, branchScope, children);
                        _probeMain.Append("}\n");
                        branches.Add(new MarkupBranch(condition?.Expr.Marker, children, branch.Line));
                    }
                    return new MarkupIf(branches, ifNode.Line);
                }
                case MarkupForEach forEach:
                {
                    if (loop != null)
                    {
                        for (LoopScope? ancestor = loop; ancestor != null; ancestor = ancestor.Parent)
                        {
                            if (string.Equals(ancestor.VarName, forEach.VarName, StringComparison.Ordinal))
                            {
                                throw Error(forEach.Line, $"Nested @foreach iteration variable '{forEach.VarName}' conflicts with an enclosing loop variable in C# template mode. Use a distinct variable name.");
                            }
                        }
                    }
                    int loopId = _loops.Count;
                    string collectionRaw = forEach.CollectionExpr.Trim();
                    var scopeLoop = new LoopScope
                    {
                        Id = loopId,
                        Parent = loop,
                        VarName = forEach.VarName,
                        Line = forEach.Line,
                        CollectionProbeRaw = collectionRaw,
                        CollectionEmitRaw = RewriteScopeIdentifiers(collectionRaw, scope, forEach.Line),
                        CollectionProbeVar = $"__col{loopId}",
                        LoopVarProbeVar = $"__lv{loopId}",
                    };
                    _loops.Add(scopeLoop);
                    loop?.Children.Add(scopeLoop);

                    _probeMain.Append("{\n");
                    AppendLineDirective(_probeMain, forEach.Line);
                    _probeMain.Append("var ").Append(scopeLoop.CollectionProbeVar).Append(" = ").Append(scopeLoop.CollectionProbeRaw).AppendLine(";");
                    _probeMain.AppendLine("#line hidden");
                    _probeMain.Append("foreach (var ").Append(forEach.VarName).Append(" in ").Append(scopeLoop.CollectionProbeVar).AppendLine(")");
                    _probeMain.AppendLine("{");
                    _probeMain.Append("var ").Append(scopeLoop.LoopVarProbeVar).Append(" = ").Append(forEach.VarName).AppendLine(";");
                    var children = new List<MarkupNode>();
                    WalkNodes(forEach.Children, scopeLoop, scope, children);
                    _probeMain.Append("}\n}\n");
                    return new MarkupForEach(forEach.VarName, scopeLoop.WxmlCollectionExpr, children, forEach.Line);
                }
                default:
                    throw new CompileException($"Unsupported node type {node.GetType().Name} in C# template mode ({_pathDisplay}).");
            }
        }

        private void RegisterStatementBlock(MarkupStatementBlock statementBlock, LoopScope? loop, LexicalScope scope)
        {
            if (loop != null)
            {
                throw Error(statementBlock.Line, "Inline '@{ ... }' statement blocks inside @foreach are not supported in C# template mode yet; compute the value in a helper method or precompute the collection in @code.");
            }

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
                            string initEmit = RewriteScopeIdentifiers(variable.Initializer.Value.ToFullString().Trim(), scope, statementBlock.Line);
                            var binding = new LocalBinding
                            {
                                Name = name,
                                FieldName = $"__tplL_{blockId}_{name}",
                                Block = plan,
                            };
                            plan.Locals.Add(binding);
                            plan.EmitStatements.Add($"{binding.FieldName} = {initEmit};");
                            scope.Bind(name, binding.FieldName);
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
                        string exprEmit = RewriteScopeIdentifiers(expressionStatement.Expression.ToFullString().Trim(), scope, statementBlock.Line);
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
            string emitRaw = RewriteScopeIdentifiers(raw, scope, line);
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
            };
            if (kind == ExprKind.LoopKey && loop == null)
            {
                throw Error(line, "@key expression outside @foreach.");
            }
            _exprs.Add(expr);
            loop?.Exprs.Add(expr);
            AppendProbeExpr(expr);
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
            string outerRewritten = RewriteScopeIdentifiers(rawOriginal, scope, line);
            ExpressionSyntax syntax = ParseExpression(outerRewritten, line);
            List<SingleVariableDesignationSyntax> designations = syntax.DescendantNodes()
                .OfType<SingleVariableDesignationSyntax>()
                .Where(d => d.Identifier.Text != "_")
                .ToList();

            var binders = new List<BinderPlan>();
            string emitRaw = outerRewritten;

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
                    };
                    string accessorArgs = string.Join(", ", loop != null ? loop.Chain().Select(l => l.VarName) : Enumerable.Empty<string>());
                    binder.AccessorCall = $"{binder.AccessorName}({accessorArgs})";
                    binder.MatchCall = $"{binder.MatchName}({accessorArgs})";
                    _binders.Add(binder);
                    binders.Add(binder);
                    patternToBinder[pattern] = binder;
                    nameToBinder[name] = binder;
                }

                var rewriter = new ConditionBinderRewriter(patternToBinder, nameToBinder);
                if (rewriter.Visit(syntax) is ExpressionSyntax rewrittenCondition)
                {
                    emitRaw = rewrittenCondition.ToString();
                }
                var sourceRewriter = new ScopeIdentifierRewriter(name => nameToBinder.TryGetValue(name, out BinderPlan? b) ? b.AccessorCall : null);
                foreach (BinderPlan binder in binders)
                {
                    ExpressionSyntax sourceExpression = binder.OriginalIsExpression.Expression;
                    binder.SourceExpr = sourceRewriter.Visit(sourceExpression)?.ToString() ?? sourceExpression.ToString();
                }
            }

            int id = _nextId++;
            var expr = new TemplateExpr
            {
                Id = id,
                Kind = loop == null ? ExprKind.TopCondition : ExprKind.LoopCondition,
                Raw = rawOriginal,
                ProbeRaw = rawOriginal,
                EmitRaw = emitRaw,
                Line = line,
                Loop = loop,
                Marker = $"__AWA2WX_T_{id}__",
                ProbeVar = $"__p{id}",
            };
            _exprs.Add(expr);
            loop?.Exprs.Add(expr);
            return new ConditionPlan(expr, binders);
        }

        private string RewriteScopeIdentifiers(string raw, LexicalScope scope, int line)
        {
            if (!scope.HasBindings) return raw;
            ExpressionSyntax syntax = ParseExpression(raw, line);
            var rewriter = new ScopeIdentifierRewriter(name => scope.TryLookup(name, out string? replacement) ? replacement : null);
            SyntaxNode? rewritten = rewriter.Visit(syntax);
            return rewritten?.ToString() ?? raw;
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
                case MemberAccessExpressionSyntax:
                {
                    // Method group (e.g. Store.ClearFilters) -> generated wrapper that invokes it.
                    return CreateWrapperEvent(handler + "()", handler + "()", hasInputParam: false, inputParamName: null, line);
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
            if (isAsync)
            {
                throw Error(line, "Async lambda event handlers are not supported in C# template mode yet; move the logic into an async component method.");
            }

            List<ParameterSyntax> paramList = parameters.ToList();
            if (paramList.Count > 1)
            {
                throw Error(line, "Lambda event handlers with more than one parameter are not supported in C# template mode yet.");
            }

            if (body is BlockSyntax blockBody)
            {
                if (paramList.Count == 0)
                {
                    if (loop != null)
                    {
                        if (blockBody.Statements.Count == 1 && blockBody.Statements[0] is ExpressionStatementSyntax singleStatement)
                        {
                            ExpressionSyntax singleExpr = singleStatement.Expression;
                            if (TryGetDiscardAssignment(singleExpr, out ExpressionSyntax? inner))
                            {
                                singleExpr = inner!;
                            }
                            if (singleExpr is InvocationExpressionSyntax loopInvocation
                                && loopInvocation.Expression is IdentifierNameSyntax)
                            {
                                return ProcessInvocation(loopInvocation, loopInvocation.ToString(), line, loop, scope);
                            }
                        }
                        throw Error(line, "Block lambda event handlers inside @foreach support a single component method call only in C# template mode yet.");
                    }
                    EnsureNoScopeCapture(blockBody, scope, line, paramList);
                    return CreateWrapperEvent(blockBody.ToString(), blockBody.ToString(), hasInputParam: false, inputParamName: null, line, isBlockBody: true);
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
                EnsureNoScopeCapture(blockBody, scope, line, paramList);
                return CreateWrapperEvent(blockBody.ToString(), blockBody.ToString(), hasInputParam: true, inputParamName: blockParamName, line, isBlockBody: true);
            }

            if (body is not ExpressionSyntax bodyExpr)
            {
                throw Error(line, "Unsupported lambda event body in C# template mode.");
            }

            if (paramList.Count == 0)
            {
                if (bodyExpr is InvocationExpressionSyntax invocation && invocation.Expression is IdentifierNameSyntax)
                {
                    return ProcessInvocation(invocation, invocation.ToString(), line, loop, scope);
                }
                if (loop != null)
                {
                    throw Error(line, "Lambda event handlers inside @foreach are only supported for simple component method calls in C# template mode.");
                }
                EnsureNoScopeCapture(bodyExpr, scope, line, paramList);
                string bodyText = bodyExpr.ToString();
                string effective = bodyText;
                if (TryGetDiscardAssignment(bodyExpr, out ExpressionSyntax? inner))
                {
                    effective = inner!.ToString();
                }
                return CreateWrapperEvent(bodyText, effective, hasInputParam: false, inputParamName: null, line);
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
            EnsureNoScopeCapture(bodyExpr, scope, line, paramList);
            string lambdaBodyText = bodyExpr.ToString();
            string lambdaEffective = lambdaBodyText;
            if (TryGetDiscardAssignment(bodyExpr, out ExpressionSyntax? lambdaInner))
            {
                lambdaEffective = lambdaInner!.ToString();
            }
            return CreateWrapperEvent(lambdaBodyText, lambdaEffective, hasInputParam: true, inputParamName: paramName, line);
        }

        private void EnsureNoScopeCapture(SyntaxNode node, LexicalScope scope, int line, IReadOnlyList<ParameterSyntax> parameters)
        {
            if (!scope.HasBindings) return;
            var parameterNames = new HashSet<string>(parameters.Select(p => p.Identifier.Text), StringComparer.Ordinal);
            foreach (IdentifierNameSyntax identifier in node.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>())
            {
                if (!IsIdentifierReference(identifier)) continue;
                string name = identifier.Identifier.Text;
                if (parameterNames.Contains(name)) continue;
                if (scope.TryLookup(name, out _))
                {
                    throw Error(line, $"Event handler references template variable '{name}' which cannot be captured by a generated wrapper method yet; move the handler into @code or use a direct method call.");
                }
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
                plan.Args.AddRange(eventArgs);
                _events.Add(plan);
                _processedEventCount++;
                return plan.Marker;
            }
            if (invocation.Expression is MemberAccessExpressionSyntax)
            {
                if (loop != null)
                {
                    throw Error(line, "Member event calls inside @foreach are not supported in C# template mode yet. Use a component method directly.");
                }
                EnsureNoScopeCapture(invocation, scope, line, Array.Empty<ParameterSyntax>());
                string callText = originalText;
                return CreateWrapperEvent(callText, callText, hasInputParam: false, inputParamName: null, line);
            }
            throw Error(line, $"Unsupported event invocation '{originalText}'.");
        }

        private string CreateWrapperEvent(string probeBodyText, string effectiveBodyText, bool hasInputParam, string? inputParamName, int line, bool isBlockBody = false)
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
            };
            _events.Add(plan);
            _processedEventCount++;
            return plan.WrapperName;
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

                if (!declarators.TryGetValue(loop.LoopVarProbeVar, out VariableDeclaratorSyntax? loopVarDeclarator)
                    || loopVarDeclarator.Initializer?.Value is not IdentifierNameSyntax loopVarIdentifier)
                {
                    throw Error(loop.Line, "Could not resolve @foreach iteration variable type.");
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
                if (lambda.Body is ExpressionSyntax lambdaBody)
                {
                    ExpressionSyntax effective = lambdaBody;
                    if (lambdaBody is AssignmentExpressionSyntax assign
                        && assign.IsKind(SyntaxKind.SimpleAssignmentExpression)
                        && assign.Left is IdentifierNameSyntax id
                        && id.Identifier.Text == "_")
                    {
                        effective = assign.Right;
                    }
                    ITypeSymbol? type = model.GetTypeInfo(effective).Type ?? model.GetTypeInfo(effective).ConvertedType;
                    evt.IsAsync = IsTaskLike(type);
                }
                else if (lambda.Body is BlockSyntax blockBody)
                {
                    evt.IsBlockBody = true;
                    evt.IsAsync = blockBody.DescendantNodes().OfType<AwaitExpressionSyntax>().Any();
                }
            }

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
                        ISymbol? rootSymbol = expr.ProbeModel.GetSymbolInfo(path![0]).Symbol;
                        if (IsPublicViewMember(rootSymbol))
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
                        if (string.Equals(candidate.VarName, rootName, StringComparison.Ordinal))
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
                                HelperName = $"__tplH_{expr.Id}",
                                Expr = expr,
                                Raw = expr.EmitRaw,
                                Line = expr.Line,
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
                    HelperName = $"__tplH_{expr.Id}",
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
                if (evt.Kind != EventKind.Dispatch) continue;
                var args = evt.Args.Select(a => a.Literal ?? a.Expr?.Resolved ?? "null");
                string finalHandler = evt.MethodName + "(" + string.Join(", ", args) + ")";
                _replacements[evt.Marker!] = finalHandler;
                evt.FinalHandler = finalHandler;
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

            foreach (EventPlan evt in _events.Where(e => e.Kind == EventKind.Wrapper))
            {
                sb.Append("    void __awa2wx_probe_evt_").Append(evt.Id).AppendLine("()");
                sb.AppendLine("    {");
                if (evt.HasInputParam)
                {
                    sb.Append("        AwAUI.InputEvent ").Append(evt.InputParamName).AppendLine(" = null;");
                }
                AppendLineDirective(sb, evt.Line);
                sb.Append("        System.Action __act").Append(evt.Id).Append(" = () => ").Append(evt.ProbeBody).AppendLine(";");
                sb.AppendLine("#line hidden");
                sb.AppendLine("    }");
                sb.AppendLine();
            }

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

        private string FormatLoopParams(LoopScope? loop)
        {
            if (loop == null) return string.Empty;
            return string.Join(", ", loop.Chain().Select(l => l.ElementTypeText + " " + l.VarName));
        }

        private static string CollectionHelperName(LoopScope loop) => $"__loopSrc_{loop.Id}";

        private string WrapperHelperArgs(LoopScope loop)
        {
            List<LoopScope> chain = loop.Chain().ToList();
            int depth = chain.Count - 1;
            var args = new List<string>();
            for (int k = 0; k <= depth; k++)
            {
                if (k == depth)
                {
                    args.Add("__src");
                }
                else
                {
                    var sb = new StringBuilder("__parent");
                    for (int p = 0; p < depth - k - 1; p++) sb.Append(".__parent");
                    sb.Append(".__src");
                    args.Add(sb.ToString());
                }
            }
            return string.Join(", ", args);
        }

        private string? BinderGuard(string text)
        {
            var guards = new List<string>();
            foreach (BinderPlan binder in _binders)
            {
                if (text.Contains(binder.AccessorName + "(", StringComparison.Ordinal)
                    || text.Contains(binder.MatchName + "(", StringComparison.Ordinal))
                {
                    guards.Add(binder.MatchCall);
                }
            }
            return guards.Count == 0 ? null : string.Join(" && ", guards);
        }

        private string? BinderGuard(TemplateExpr expr) => BinderGuard(expr.EmitRaw);

        private string? BuildGeneratedSource()
        {
            List<TemplateExpr> topGetters = _exprs.Where(e => e.TopPropertyName != null).ToList();
            List<EventPlan> wrapperEvents = _events.Where(e => e.Kind == EventKind.Wrapper).ToList();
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
                sb.AppendLine();
                foreach (WrapperProp prop in loop.WrapperProps)
                {
                    sb.Append("        public object ").Append(prop.Name)
                        .Append(" => __owner.").Append(prop.HelperName).Append('(')
                        .Append(WrapperHelperArgs(loop)).Append(");").AppendLine();
                }
                List<LoopScope> childLoops = _loops.Where(l => l.Parent == loop).ToList();
                if (childLoops.Count > 0) sb.AppendLine();
                foreach (LoopScope child in childLoops)
                {
                    sb.Append("        public object ").Append(child.LoopPropertyName).AppendLine();
                    sb.AppendLine("        {");
                    sb.AppendLine("            get");
                    sb.AppendLine("            {");
                    sb.Append("                var __awa2wxItems = new List<").Append(child.WrapperClassName).AppendLine(">();");
                    AppendLineDirective(sb, child.Line);
                    sb.Append("                foreach (var ").Append(child.VarName).Append(" in __owner.")
                        .Append(CollectionHelperName(child)).Append('(').Append(WrapperHelperArgs(loop)).AppendLine("))");
                    sb.AppendLine("#line hidden");
                    sb.AppendLine("                {");
                    sb.Append("                    __awa2wxItems.Add(new ").Append(child.WrapperClassName)
                        .Append(" { __owner = __owner, __parent = this, __src = ").Append(child.VarName).Append(" });").AppendLine();
                    sb.AppendLine("                }");
                    sb.AppendLine("                return __awa2wxItems;");
                    sb.AppendLine("            }");
                    sb.AppendLine("        }");
                }
                sb.AppendLine("    }");
                sb.AppendLine();
            }

            foreach (LoopScope loop in _loops.Where(l => l.Parent == null))
            {
                sb.Append("    public object ").Append(loop.LoopPropertyName).AppendLine();
                sb.AppendLine("    {");
                sb.AppendLine("        get");
                sb.AppendLine("        {");
                sb.Append("            var __awa2wxItems = new List<").Append(loop.WrapperClassName).AppendLine(">();");
                AppendLineDirective(sb, loop.Line);
                sb.Append("            foreach (var ").Append(loop.VarName).Append(" in ").Append(loop.CollectionEmitRaw).AppendLine(")");
                sb.AppendLine("#line hidden");
                sb.AppendLine("            {");
                sb.Append("                __awa2wxItems.Add(new ").Append(loop.WrapperClassName)
                    .Append(" { __owner = this, __src = ").Append(loop.VarName).Append(" });").AppendLine();
                sb.AppendLine("            }");
                sb.AppendLine("            return __awa2wxItems;");
                sb.AppendLine("        }");
                sb.AppendLine("    }");
                sb.AppendLine();
            }

            foreach (BinderPlan binder in _binders)
            {
                string patternWithBinder = binder.StrippedPattern + " __b";
                AppendLineDirective(sb, binder.Line);
                sb.Append("    private ").Append(binder.TypeText).Append(' ').Append(binder.AccessorName)
                    .Append('(').Append(FormatLoopParams(binder.Loop)).AppendLine(")");
                sb.AppendLine("    {");
                sb.Append("        var __v = ").Append(binder.SourceExpr).AppendLine(";");
                sb.Append("        return __v switch { ").Append(patternWithBinder).Append(" => __b, _ => default };").AppendLine();
                sb.AppendLine("    }");
                sb.AppendLine("#line hidden");
                sb.AppendLine();

                AppendLineDirective(sb, binder.Line);
                sb.Append("    private bool ").Append(binder.MatchName)
                    .Append('(').Append(FormatLoopParams(binder.Loop)).AppendLine(")");
                sb.AppendLine("    {");
                sb.Append("        var __v = ").Append(binder.SourceExpr).AppendLine(";");
                sb.Append("        return __v switch { ").Append(patternWithBinder).Append(" => true, _ => false };").AppendLine();
                sb.AppendLine("    }");
                sb.AppendLine("#line hidden");
                sb.AppendLine();
            }

            foreach (LoopScope loop in _loops)
            {
                if (loop.Parent != null)
                {
                    AppendLineDirective(sb, loop.Line);
                    sb.Append("    private ").Append(loop.CollectionTypeText).Append(' ')
                        .Append(CollectionHelperName(loop)).Append('(').Append(FormatLoopParams(loop.Parent))
                        .Append(") => ").Append(loop.CollectionEmitRaw).AppendLine(";");
                    sb.AppendLine("#line hidden");
                }
                foreach (WrapperProp prop in loop.WrapperProps)
                {
                    string body = prop.Raw;
                    if (prop.Expr != null && prop.Expr.Kind is ExprKind.LoopValue or ExprKind.LoopKey or ExprKind.LoopCondition)
                    {
                        string? guard = BinderGuard(prop.Expr);
                        if (guard != null)
                        {
                            body = prop.Expr.Kind == ExprKind.LoopCondition
                                ? $"({guard}) && ({prop.Raw})"
                                : $"({guard}) ? (object)({prop.Raw}) : null";
                        }
                    }
                    AppendLineDirective(sb, prop.Line);
                    sb.Append("    private object ").Append(prop.HelperName).Append('(')
                        .Append(FormatLoopParams(loop)).Append(") => ")
                        .Append(body).AppendLine(";");
                    sb.AppendLine("#line hidden");
                }
                if (loop.Parent != null || loop.WrapperProps.Count > 0) sb.AppendLine();
            }

            foreach (BlockPlan block in _blocks)
            {
                foreach (LocalBinding local in block.Locals)
                {
                    AppendLineDirective(sb, block.Line);
                    sb.Append("    private ").Append(local.TypeText).Append(' ').Append(local.FieldName).AppendLine(" = default;");
                    sb.AppendLine("#line hidden");
                }
            }
            if (_blocks.Count > 0) sb.AppendLine();

            if (_blocks.Count > 0)
            {
                sb.AppendLine("    internal void __tplRefresh()");
                sb.AppendLine("    {");
                foreach (BlockPlan block in _blocks)
                {
                    string? guard = null;
                    foreach (string statement in block.EmitStatements)
                    {
                        string? statementGuard = BinderGuard(statement);
                        if (statementGuard != null)
                        {
                            guard = guard == null ? statementGuard : guard + " && " + statementGuard;
                        }
                    }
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
                string body = expr.EmitRaw;
                string? guard = BinderGuard(expr);
                if (guard != null)
                {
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
                string parameters = evt.HasInputParam ? "AwAUI.InputEvent " + evt.InputParamName : string.Empty;
                AppendLineDirective(sb, evt.Line);
                string returnType = evt.IsAsync ? "async System.Threading.Tasks.Task" : "void";
                sb.Append("    public ").Append(returnType).Append(' ').Append(evt.WrapperName)
                    .Append('(').Append(parameters).AppendLine(")");
                sb.AppendLine("    {");
                if (evt.IsBlockBody)
                {
                    sb.Append("        ").AppendLine(evt.EffectiveBody);
                }
                else if (evt.IsAsync)
                {
                    sb.Append("        await ").Append(evt.EffectiveBody).AppendLine(";");
                }
                else
                {
                    sb.Append("        ").Append(evt.EffectiveBody).AppendLine(";");
                }
                sb.AppendLine("    }");
                sb.AppendLine("#line hidden");
            }

            sb.AppendLine("}");
            sb.AppendLine("#line default");
            return sb.ToString();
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

            public ScopeIdentifierRewriter(Func<string, string?> lookup)
            {
                _lookup = lookup;
            }

            public override SyntaxNode? VisitIdentifierName(IdentifierNameSyntax node)
            {
                if (IsIdentifierReference(node))
                {
                    string? replacement = _lookup(node.Identifier.Text);
                    if (replacement != null)
                    {
                        return SyntaxFactory.ParseExpression(replacement).WithTriviaFrom(node);
                    }
                }
                return base.VisitIdentifierName(node);
            }
        }

        private sealed class ConditionBinderRewriter : CSharpSyntaxRewriter
        {
            private readonly Dictionary<PatternSyntax, BinderPlan> _patternMap;
            private readonly Dictionary<string, BinderPlan> _nameMap;

            public ConditionBinderRewriter(Dictionary<PatternSyntax, BinderPlan> patternMap, Dictionary<string, BinderPlan> nameMap)
            {
                _patternMap = patternMap;
                _nameMap = nameMap;
            }

            public override SyntaxNode? VisitIsPatternExpression(IsPatternExpressionSyntax node)
            {
                if (_patternMap.TryGetValue(node.Pattern, out BinderPlan? binder))
                {
                    return SyntaxFactory.ParseExpression(binder.MatchCall).WithTriviaFrom(node);
                }
                ExpressionSyntax? visitedExpression = Visit(node.Expression) as ExpressionSyntax;
                PatternSyntax? visitedPattern = Visit(node.Pattern) as PatternSyntax;
                return node.WithExpression(visitedExpression ?? node.Expression)
                    .WithPattern(visitedPattern ?? node.Pattern);
            }

            public override SyntaxNode? VisitIdentifierName(IdentifierNameSyntax node)
            {
                if (IsIdentifierReference(node) && _nameMap.TryGetValue(node.Identifier.Text, out BinderPlan? binder))
                {
                    return SyntaxFactory.ParseExpression(binder.AccessorCall).WithTriviaFrom(node);
                }
                return base.VisitIdentifierName(node);
            }
        }

        private sealed class LexicalScope
        {
            private readonly LexicalScope? _parent;
            private readonly Dictionary<string, string> _names = new(StringComparer.Ordinal);

            public LexicalScope(LexicalScope? parent)
            {
                _parent = parent;
            }

            public bool HasBindings => _names.Count > 0 || (_parent?.HasBindings ?? false);

            public LexicalScope Child() => new(this);

            public void Bind(string name, string replacement)
            {
                _names[name] = replacement;
            }

            public bool TryLookup(string name, out string? replacement)
            {
                if (_names.TryGetValue(name, out string? value))
                {
                    replacement = value;
                    return true;
                }
                if (_parent != null) return _parent.TryLookup(name, out replacement);
                replacement = null;
                return false;
            }

            public bool ContainsName(string name)
            {
                if (_names.ContainsKey(name)) return true;
                return _parent?.ContainsName(name) ?? false;
            }
        }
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
    }

    private sealed class LoopScope
    {
        public int Id;
        public LoopScope? Parent;
        public string VarName = string.Empty;
        public int Line;
        public string CollectionProbeRaw = string.Empty;
        public string CollectionEmitRaw = string.Empty;
        public string CollectionProbeVar = string.Empty;
        public string LoopVarProbeVar = string.Empty;
        public string CollectionTypeText = "object";
        public List<LoopScope> Children { get; } = new();
        public List<TemplateExpr> Exprs { get; } = new();
        public string ElementTypeText = "object";
        public ISymbol? VarSymbol;
        public List<WrapperProp> WrapperProps { get; } = new();
        public Dictionary<string, WrapperProp> MemberProps { get; } = new(StringComparer.Ordinal);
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
        public string HelperName = string.Empty;
        public TemplateExpr? Expr;
        public string Raw = string.Empty;
        public int Line;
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
        public string AccessorName => $"__tpl_bind_{Id}";
        public string MatchName => $"__tpl_match_{Id}";
        public string ProbeVar => $"__bind{Id}";
        public string AccessorCall = string.Empty;
        public string MatchCall = string.Empty;
    }

    private sealed class BlockPlan
    {
        public int Id;
        public int Line;
        public string RawCode = string.Empty;
        public int ProbeOffset;
        public int ProbeLength;
        public List<LocalBinding> Locals { get; } = new();
        public List<string> EmitStatements { get; } = new();
    }

    private sealed class LocalBinding
    {
        public string Name = string.Empty;
        public string FieldName = string.Empty;
        public string TypeText = "object";
        public BlockPlan Block = null!;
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
        public string? FinalHandler;
        public string WrapperName => $"__evt_{Id}";
    }

    private sealed class EventArg
    {
        public TemplateExpr? Expr;
        public string? Literal;
    }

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
