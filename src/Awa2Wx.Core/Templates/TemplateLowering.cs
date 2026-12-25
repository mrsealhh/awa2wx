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
        private readonly List<EventPlan> _events = new();
        private readonly List<MarkupNode> _loweredNodes = new();

        private int _nextId;
        private int _processedEventCount;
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
            WalkNodes(_document.Nodes, loop: null, _loweredNodes);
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

        private void WalkNodes(List<MarkupNode> nodes, LoopScope? loop, List<MarkupNode> output)
        {
            foreach (MarkupNode node in nodes)
            {
                output.Add(WalkNode(node, loop));
            }
        }

        private MarkupNode WalkNode(MarkupNode node, LoopScope? loop)
        {
            switch (node)
            {
                case MarkupText text:
                    return new MarkupText(RewriteRaw(text.Raw, text.Line, loop), text.Line);
                case MarkupElement element:
                {
                    var attrs = new List<MarkupAttr>();
                    foreach (MarkupAttr attr in element.Attrs)
                    {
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
                                TemplateExpr keyExpr = CreateExpr(rawKey, element.Line, loop, ExprKind.LoopKey);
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
                            string newHandler = ProcessEvent(attr, element.Line, loop);
                            attrs.Add(new MarkupAttr(attr.Name, newHandler, attr.HasValue));
                            continue;
                        }
                        if (!attr.HasValue)
                        {
                            attrs.Add(attr);
                            continue;
                        }
                        string value = RewriteRaw(attr.Value, element.Line, loop);
                        attrs.Add(new MarkupAttr(attr.Name, value, true));
                    }
                    var children = new List<MarkupNode>();
                    WalkNodes(element.Children, loop, children);
                    return new MarkupElement(element.Tag, attrs, children, element.Line);
                }
                case MarkupIf ifNode:
                {
                    var branches = new List<MarkupBranch>();
                    foreach (MarkupBranch branch in ifNode.Branches)
                    {
                        string? condition = branch.Condition;
                        if (condition != null)
                        {
                            ExpressionSyntax parsed = ParseExpression(condition, branch.Line);
                            if (parsed.DescendantNodes().OfType<SingleVariableDesignationSyntax>().Any(d => d.Identifier.Text != "_"))
                            {
                                throw Error(branch.Line, "Pattern variable binders in @if conditions are not supported in C# template mode yet. Compute the value in @code or use a plain bool expression.");
                            }
                            TemplateExpr expr = CreateExpr(condition, branch.Line, loop, loop == null ? ExprKind.TopCondition : ExprKind.LoopCondition);
                            condition = expr.Marker;
                        }
                        var children = new List<MarkupNode>();
                        WalkNodes(branch.Children, loop, children);
                        branches.Add(new MarkupBranch(condition, children, branch.Line));
                    }
                    return new MarkupIf(branches, ifNode.Line);
                }
                case MarkupForEach forEach:
                {
                    if (loop != null)
                    {
                        throw Error(forEach.Line, "Nested @foreach is not supported in C# template mode yet. Flatten the collection in @code or compute the inner loop in a component method.");
                    }
                    int loopId = _loops.Count;
                    var scope = new LoopScope
                    {
                        Id = loopId,
                        VarName = forEach.VarName,
                        Line = forEach.Line,
                        CollectionRaw = forEach.CollectionExpr.Trim(),
                        CollectionProbeVar = $"__col{loopId}",
                        LoopVarProbeVar = $"__lv{loopId}",
                    };
                    _loops.Add(scope);
                    var children = new List<MarkupNode>();
                    WalkNodes(forEach.Children, scope, children);
                    return new MarkupForEach(forEach.VarName, scope.LoopPropertyName, children, forEach.Line);
                }
                default:
                    throw new CompileException($"Unsupported node type {node.GetType().Name} in C# template mode ({_pathDisplay}).");
            }
        }

        private string RewriteRaw(string raw, int line, LoopScope? loop)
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
                TemplateExpr expr = CreateExpr(exprText, line, loop, loop == null ? ExprKind.TopValue : ExprKind.LoopValue);
                sb.Append("@(").Append(expr.Marker).Append(')');
            }
            return sb.ToString();
        }

        private TemplateExpr CreateExpr(string raw, int line, LoopScope? loop, ExprKind kind)
        {
            raw = raw.Trim();
            ParseExpression(raw, line);
            int id = _nextId++;
            var expr = new TemplateExpr
            {
                Id = id,
                Kind = kind,
                Raw = raw,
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
            return expr;
        }

        private string ProcessEvent(MarkupAttr attr, int line, LoopScope? loop)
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
                    return ProcessLambda(parenLambda.ParameterList.Parameters, parenLambda.Body, parenLambda.AsyncKeyword != default, eventKey, line, loop);
                case SimpleLambdaExpressionSyntax simpleLambda:
                    return ProcessLambda(new[] { simpleLambda.Parameter }, simpleLambda.Body, simpleLambda.AsyncKeyword != default, eventKey, line, loop);
                case InvocationExpressionSyntax invocation:
                    return ProcessInvocation(invocation, handler, line, loop);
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
            LoopScope? loop)
        {
            if (isAsync)
            {
                throw Error(line, "Async lambda event handlers are not supported in C# template mode yet; move the logic into an async component method.");
            }
            if (body is not ExpressionSyntax bodyExpr)
            {
                throw Error(line, "Lambda event handlers with block bodies are not supported in C# template mode yet. Use a component method or a single expression lambda.");
            }
            List<ParameterSyntax> paramList = parameters.ToList();
            if (paramList.Count > 1)
            {
                throw Error(line, "Lambda event handlers with more than one parameter are not supported in C# template mode yet.");
            }
            if (paramList.Count == 0)
            {
                if (bodyExpr is InvocationExpressionSyntax invocation && invocation.Expression is IdentifierNameSyntax)
                {
                    return ProcessInvocation(invocation, invocation.ToString(), line, loop);
                }
                if (loop != null)
                {
                    throw Error(line, "Lambda event handlers inside @foreach are only supported for simple component method calls in C# template mode yet.");
                }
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
            string lambdaBodyText = bodyExpr.ToString();
            string lambdaEffective = lambdaBodyText;
            if (TryGetDiscardAssignment(bodyExpr, out ExpressionSyntax? lambdaInner))
            {
                lambdaEffective = lambdaInner!.ToString();
            }
            return CreateWrapperEvent(lambdaBodyText, lambdaEffective, hasInputParam: true, inputParamName: paramName, line);
        }

        private string ProcessInvocation(InvocationExpressionSyntax invocation, string originalText, int line, LoopScope? loop)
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
                        TemplateExpr argExpr = CreateExpr(rawArg, line, loop, loop == null ? ExprKind.TopValue : ExprKind.LoopValue);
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
                string callText = originalText;
                return CreateWrapperEvent(callText, callText, hasInputParam: false, inputParamName: null, line);
            }
            throw Error(line, $"Unsupported event invocation '{originalText}'.");
        }

        private string CreateWrapperEvent(string probeBodyText, string effectiveBodyText, bool hasInputParam, string? inputParamName, int line)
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
                if (!declarators.TryGetValue(expr.ProbeVar, out VariableDeclaratorSyntax? declarator)
                    || declarator.Initializer == null)
                {
                    throw Error(expr.Line, $"Could not resolve template expression '{expr.Raw}'.");
                }
                ExpressionSyntax probeNode = declarator.Initializer.Value;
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
                if (!declarators.TryGetValue(loop.LoopVarProbeVar, out VariableDeclaratorSyntax? loopVarDeclarator)
                    || loopVarDeclarator.Initializer?.Value is not IdentifierNameSyntax loopVarIdentifier)
                {
                    throw Error(loop.Line, "Could not resolve @foreach iteration variable type.");
                }
                ITypeSymbol? elementType = model.GetTypeInfo(loopVarIdentifier).Type ?? model.GetTypeInfo(loopVarIdentifier).ConvertedType;
                if (elementType == null || elementType.TypeKind == TypeKind.Error)
                {
                    throw Error(loop.Line, $"Could not determine element type for @foreach over '{loop.CollectionRaw}'.");
                }
                string elementDisplay = TypeDisplay(elementType);
                if (elementDisplay.Contains("anonymous", StringComparison.OrdinalIgnoreCase))
                {
                    throw Error(loop.Line, "@foreach over an anonymous type is not supported in C# template mode yet. Introduce a named record/class in @code.");
                }
                loop.ElementTypeText = elementDisplay;
                loop.VarSymbol = model.GetSymbolInfo(loopVarIdentifier).Symbol;
            }

            foreach (EventPlan evt in _events.Where(e => e.Kind == EventKind.Wrapper))
            {
                string probeLocal = $"__act{evt.Id}";
                if (!declarators.TryGetValue(probeLocal, out VariableDeclaratorSyntax? declarator)
                    || declarator.Initializer?.Value is not LambdaExpressionSyntax lambda
                    || lambda.Body is not ExpressionSyntax lambdaBody)
                {
                    throw Error(evt.Line, "Could not resolve lambda event expression.");
                }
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

            AssignLowerings();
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
                            expr.Resolved = expr.Raw;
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
                bool isSimpleLoopMember = expr.Kind != ExprKind.LoopCondition
                    && foundLoopPath
                    && isMemberAccess
                    && loopPath != null
                    && loopPath.Count == 2
                    && loopPath[0].Identifier.Text == loop.VarName;
                if (isSimpleLoopMember)
                {
                    string propertyName = loopPath![1].Identifier.Text;
                    if (propertyName is not "__owner" and not "__src")
                    {
                        if (!loop.MemberProps.TryGetValue(propertyName, out WrapperProp? memberProp))
                        {
                            memberProp = new WrapperProp
                            {
                                Name = propertyName,
                                HelperName = $"__tplH_{expr.Id}",
                                Expr = expr,
                                Raw = expr.Raw,
                                Line = expr.Line,
                            };
                            loop.WrapperProps.Add(memberProp);
                            loop.MemberProps[propertyName] = memberProp;
                        }
                        expr.WrapperProp = memberProp;
                        expr.KeepSimple = true;
                        expr.Resolved = $"{loop.VarName}.{propertyName}";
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
                    Raw = expr.Raw,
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

            List<TemplateExpr> topExprs = _exprs.Where(e => e.Loop == null && !e.SkipProbe).ToList();
            if (topExprs.Count > 0 || _events.Any(e => e.Kind == EventKind.Dispatch && e.Args.Any(a => a.Expr?.Loop == null)))
            {
                sb.AppendLine("    void __awa2wx_probe_top()");
                sb.AppendLine("    {");
                foreach (TemplateExpr expr in topExprs)
                {
                    AppendProbeStatement(sb, expr.ProbeVar, expr.Raw, expr.Line);
                }
                sb.AppendLine("    }");
                sb.AppendLine();
            }

            foreach (LoopScope loop in _loops)
            {
                sb.Append("    void __awa2wx_probe_loop_").Append(loop.Id).AppendLine("()");
                sb.AppendLine("    {");
                AppendLineDirective(sb, loop.Line);
                sb.Append("        var ").Append(loop.CollectionProbeVar).Append(" = ").Append(loop.CollectionRaw).AppendLine(";");
                sb.AppendLine("#line hidden");
                sb.Append("        foreach (var ").Append(loop.VarName).Append(" in ").Append(loop.CollectionProbeVar).AppendLine(")");
                sb.AppendLine("        {");
                sb.Append("            var ").Append(loop.LoopVarProbeVar).Append(" = ").Append(loop.VarName).AppendLine(";");
                foreach (TemplateExpr expr in loop.Exprs.Where(e => !e.SkipProbe))
                {
                    AppendProbeStatementIndented(sb, expr.ProbeVar, expr.Raw, expr.Line);
                }
                sb.AppendLine("        }");
                sb.AppendLine("    }");
                sb.AppendLine();
            }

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

        private void AppendProbeStatement(StringBuilder sb, string name, string raw, int line)
        {
            AppendLineDirective(sb, line);
            sb.Append("        var ").Append(name).Append(" = ").Append(raw).AppendLine(";");
            sb.AppendLine("#line hidden");
        }

        private void AppendProbeStatementIndented(StringBuilder sb, string name, string raw, int line)
        {
            AppendLineDirective(sb, line);
            sb.Append("            var ").Append(name).Append(" = ").Append(raw).AppendLine(";");
            sb.AppendLine("#line hidden");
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

        private string? BuildGeneratedSource()
        {
            List<TemplateExpr> topGetters = _exprs.Where(e => e.TopPropertyName != null).ToList();
            List<EventPlan> wrapperEvents = _events.Where(e => e.Kind == EventKind.Wrapper).ToList();
            if (topGetters.Count == 0 && _loops.Count == 0 && wrapperEvents.Count == 0)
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
                sb.Append("        internal ").Append(loop.ElementTypeText).AppendLine(" __src;");
                sb.AppendLine();
                foreach (WrapperProp prop in loop.WrapperProps)
                {
                    sb.Append("        public object ").Append(prop.Name)
                        .Append(" => __owner.").Append(prop.HelperName).Append("(__src);").AppendLine();
                }
                sb.AppendLine("    }");
                sb.AppendLine();
            }

            foreach (LoopScope loop in _loops)
            {
                sb.Append("    public object ").Append(loop.LoopPropertyName).AppendLine();
                sb.AppendLine("    {");
                sb.AppendLine("        get");
                sb.AppendLine("        {");
                sb.Append("            var __awa2wxItems = new List<").Append(loop.WrapperClassName).AppendLine(">();");
                AppendLineDirective(sb, loop.Line);
                sb.Append("            foreach (var ").Append(loop.VarName).Append(" in ").Append(loop.CollectionRaw).AppendLine(")");
                sb.AppendLine("#line hidden");
                sb.AppendLine("            {");
                sb.Append("                __awa2wxItems.Add(new ").Append(loop.WrapperClassName)
                    .Append(" { __owner = this, __src = ").Append(loop.VarName).Append(" });").AppendLine();
                sb.AppendLine("            }");
                sb.AppendLine("            return __awa2wxItems;");
                sb.AppendLine("        }");
                sb.AppendLine("    }");
                sb.AppendLine();

                foreach (WrapperProp prop in loop.WrapperProps)
                {
                    AppendLineDirective(sb, prop.Line);
                    sb.Append("    private object ").Append(prop.HelperName).Append('(')
                        .Append(loop.ElementTypeText).Append(' ').Append(loop.VarName).Append(") => ")
                        .Append(prop.Raw).AppendLine(";");
                    sb.AppendLine("#line hidden");
                }
                if (loop.WrapperProps.Count > 0) sb.AppendLine();
            }

            foreach (TemplateExpr expr in topGetters)
            {
                AppendLineDirective(sb, expr.Line);
                sb.Append("    public object ").Append(expr.TopPropertyName).Append(" => ").Append(expr.Raw).AppendLine(";");
                sb.AppendLine("#line hidden");
            }
            if (topGetters.Count > 0) sb.AppendLine();

            foreach (EventPlan evt in wrapperEvents)
            {
                string parameters = evt.HasInputParam ? "AwAUI.InputEvent " + evt.InputParamName : string.Empty;
                AppendLineDirective(sb, evt.Line);
                if (evt.IsAsync)
                {
                    sb.Append("    public async System.Threading.Tasks.Task ").Append(evt.WrapperName)
                        .Append('(').Append(parameters).AppendLine(")");
                    sb.AppendLine("    {");
                    sb.Append("        await ").Append(evt.EffectiveBody).AppendLine(";");
                    sb.AppendLine("    }");
                }
                else
                {
                    sb.Append("    public void ").Append(evt.WrapperName)
                        .Append('(').Append(parameters).AppendLine(")");
                    sb.AppendLine("    {");
                    sb.Append("        ").Append(evt.EffectiveBody).AppendLine(";");
                    sb.AppendLine("    }");
                }
                sb.AppendLine("#line hidden");
            }

            sb.AppendLine("}");
            sb.AppendLine("#line default");
            return sb.ToString();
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
        public int Line;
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
        public string VarName = string.Empty;
        public int Line;
        public string CollectionRaw = string.Empty;
        public string CollectionProbeVar = string.Empty;
        public string LoopVarProbeVar = string.Empty;
        public List<TemplateExpr> Exprs { get; } = new();
        public string ElementTypeText = "object";
        public ISymbol? VarSymbol;
        public List<WrapperProp> WrapperProps { get; } = new();
        public Dictionary<string, WrapperProp> MemberProps { get; } = new(StringComparer.Ordinal);
        public string WrapperClassName => $"__Loop{Id}Item";
        public string LoopPropertyName => $"__loop_{Id}";
    }

    private sealed class WrapperProp
    {
        public string Name = string.Empty;
        public string HelperName = string.Empty;
        public TemplateExpr? Expr;
        public string Raw = string.Empty;
        public int Line;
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
        public bool IsAsync;
        public string? FinalHandler;
        public string WrapperName => $"__evt_{Id}";
    }

    private sealed class EventArg
    {
        public TemplateExpr? Expr;
        public string? Literal;
    }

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
                    throw new CompileException($"Inline '@{{ ... }}' statement blocks are not supported in C# template mode yet (line {line}). Move the statements into @code or an event method.");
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
