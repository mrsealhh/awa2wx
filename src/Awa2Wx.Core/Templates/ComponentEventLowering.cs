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

internal sealed class ComponentEventLoweringResult
{
    public List<MarkupNode> Nodes { get; init; } = new();
    public string? GeneratedSource { get; init; }
    public int EventCount { get; init; }
}

/// <summary>
/// Lowers non-identifier component event handlers (<c>@on&lt;event&gt;="() =&gt; Handler()"</c>,
/// <c>@on&lt;event&gt;="() =&gt; _ = AsyncCall()"</c>, <c>@on&lt;event&gt;="Handler('x')"</c>) on custom
/// component tags into generated <c>__evt_c*</c> wrapper methods on the parent C# component class
/// (collected into <c>__bindings</c> by the transpiler). The rewritten WXML binds
/// <c>bind:&lt;event&gt;="__evt_cN"</c>. JS behavior pages get a clear error.
/// </summary>
internal static class ComponentEventLowering
{
    public static ComponentEventLoweringResult Lower(
        AwauiDocument document,
        string componentFullName,
        string markupRelativePath,
        IReadOnlyList<CSharpSourceFile> baseSources,
        IEnumerable<string>? projectUsings,
        IReadOnlyCollection<string> componentTags,
        bool hasCSharpComponent,
        IReadOnlyDictionary<string, string>? componentTypeNames = null,
        ComponentEventDetailResolver? eventDetails = null)
    {
        var lowerer = new Lowerer(document, componentFullName, markupRelativePath, baseSources, projectUsings, componentTags, hasCSharpComponent, componentTypeNames, eventDetails);
        return lowerer.Run();
    }

    private sealed class Lowerer
    {
        private static readonly Regex SimpleIdentifierRegex = new(@"^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.Compiled);

        private readonly AwauiDocument _document;
        private readonly string _componentFullName;
        private readonly string _path;
        private readonly IReadOnlyList<CSharpSourceFile> _baseSources;
        private readonly IReadOnlyCollection<string> _componentTags;
        private readonly bool _hasCSharp;
        private readonly string _ns;
        private readonly string _className;
        private readonly List<string> _usings;
        private readonly List<WrapperPlan> _plans = new();
        private readonly IReadOnlyDictionary<string, string>? _componentTypeNames;
        private readonly ComponentEventDetailResolver? _eventDetails;

        public Lowerer(
            AwauiDocument document,
            string componentFullName,
            string markupRelativePath,
            IReadOnlyList<CSharpSourceFile> baseSources,
            IEnumerable<string>? projectUsings,
            IReadOnlyCollection<string> componentTags,
            bool hasCSharpComponent,
            IReadOnlyDictionary<string, string>? componentTypeNames,
            ComponentEventDetailResolver? eventDetails)
        {
            _document = document;
            _componentFullName = componentFullName.Trim();
            _path = markupRelativePath.Replace('\\', '/');
            _baseSources = baseSources;
            _componentTags = componentTags;
            _hasCSharp = hasCSharpComponent;
            _componentTypeNames = componentTypeNames;
            _eventDetails = eventDetails;
            if (hasCSharpComponent)
            {
                var resolved = MarkupCSharpSynthesizer.ResolveComponent(document, componentFullName, markupRelativePath);
                _ns = resolved.Namespace;
                _className = resolved.ClassName;
                _usings = MarkupCSharpSynthesizer.BuildUsings(document, projectUsings);
            }
            else
            {
                _ns = string.Empty;
                _className = string.Empty;
                _usings = new List<string>();
            }
        }

        public ComponentEventLoweringResult Run()
        {
            List<MarkupNode> nodes = WalkNodes(_document.Nodes, Array.Empty<string>());
            if (_plans.Count == 0)
            {
                return new ComponentEventLoweringResult { Nodes = nodes };
            }

            EnsurePartialClass();
            ResolveParameterTypes();
            ResolvePlanTypes();
            string generated = BuildGeneratedSource();
            return new ComponentEventLoweringResult
            {
                Nodes = nodes,
                GeneratedSource = generated,
                EventCount = _plans.Count,
            };
        }

        private List<MarkupNode> WalkNodes(List<MarkupNode> nodes, IReadOnlyList<string> loopVars)
        {
            var result = new List<MarkupNode>(nodes.Count);
            foreach (MarkupNode node in nodes)
            {
                result.Add(WalkNode(node, loopVars));
            }
            return result;
        }

        private MarkupNode WalkNode(MarkupNode node, IReadOnlyList<string> loopVars)
        {
            switch (node)
            {
                case MarkupText:
                case MarkupStatementBlock:
                    return node;
                case MarkupIf ifNode:
                {
                    var branches = new List<MarkupBranch>(ifNode.Branches.Count);
                    foreach (MarkupBranch branch in ifNode.Branches)
                    {
                        branches.Add(new MarkupBranch(branch.Condition, WalkNodes(branch.Children, loopVars), branch.Line));
                    }
                    return new MarkupIf(branches, ifNode.Line);
                }
                case MarkupForEach forEach:
                {
                    var childLoopVars = new List<string>(loopVars) { forEach.VarName };
                    return new MarkupForEach(forEach.VarName, forEach.CollectionExpr, WalkNodes(forEach.Children, childLoopVars), forEach.Line);
                }
                case MarkupFor forNode:
                {
                    var childLoopVars = new List<string>(loopVars);
                    if (!string.IsNullOrEmpty(forNode.VarName)) childLoopVars.Add(forNode.VarName);
                    return new MarkupFor(forNode.VarName, forNode.Declaration, forNode.Condition, forNode.Incrementor, WalkNodes(forNode.Children, childLoopVars), forNode.Line);
                }
                case MarkupWhile whileNode:
                    return new MarkupWhile(whileNode.Condition, WalkNodes(whileNode.Children, loopVars), whileNode.Line);
                case MarkupSwitch switchNode:
                {
                    var sections = new List<MarkupSwitchSection>(switchNode.Sections.Count);
                    foreach (MarkupSwitchSection section in switchNode.Sections)
                    {
                        sections.Add(new MarkupSwitchSection(section.Label, section.IsDefault, WalkNodes(section.Children, loopVars), section.Line));
                    }
                    return new MarkupSwitch(switchNode.Expression, sections, switchNode.Line);
                }
                case MarkupElement element:
                {
                    var attrs = new List<MarkupAttr>(element.Attrs.Count);
                    bool isComponentTag = _componentTags.Contains(element.Tag);
                    foreach (MarkupAttr attr in element.Attrs)
                    {
                        if (isComponentTag && attr.Name.StartsWith("@on", StringComparison.Ordinal))
                        {
                            string rewritten = RewriteEvent(attr, element, loopVars);
                            attrs.Add(rewritten == attr.Value ? attr : new MarkupAttr(attr.Name, rewritten, true));
                        }
                        else
                        {
                            attrs.Add(attr);
                        }
                    }
                    List<MarkupNode> children = element.Children.Count == 0
                        ? element.Children
                        : WalkNodes(element.Children, loopVars);
                    return new MarkupElement(element.Tag, attrs, children, element.Line);
                }
                default:
                    return node;
            }
        }

        private string RewriteEvent(MarkupAttr attr, MarkupElement element, IReadOnlyList<string> loopVars)
        {
            string handler = attr.Value.Trim();
            if (handler.Length == 0)
            {
                throw Error(element.Line, $"Empty event handler for '{attr.Name}' on <{element.Tag}>.");
            }
            if (SimpleIdentifierRegex.IsMatch(handler))
            {
                return handler;
            }
            if (!_hasCSharp)
            {
                throw Error(element.Line, $"Unsupported component event expression '{attr.Name}=\"{handler}\"' on <{element.Tag}>: component event lambdas and argument calls require a C# component page; JS behavior pages must use a plain method name such as '{attr.Name}=\"OnPick\"'.");
            }

            string normalized = NormalizeSingleQuotedStrings(handler);
            SyntaxNode parsed;
            try
            {
                SyntaxNode node = SyntaxFactory.ParseExpression(normalized, options: CSharpTranspiler.ParseOptions);
                var syntaxError = node.GetDiagnostics().FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error);
                if (syntaxError != null)
                {
                    throw Error(element.Line, $"Invalid C# component event expression '{attr.Name}=\"{handler}\"' on <{element.Tag}>: {syntaxError.GetMessage()}");
                }
                parsed = node;
            }
            catch (CompileException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw Error(element.Line, $"Invalid C# component event expression '{attr.Name}=\"{handler}\"' on <{element.Tag}>: {ex.Message}");
            }

            WrapperPlan plan;
            switch (parsed)
            {
                case ParenthesizedLambdaExpressionSyntax parenLambda:
                    plan = BuildLambdaPlan(parenLambda.ParameterList.Parameters, parenLambda.Body, attr, element, loopVars, parenLambda.AsyncKeyword != default);
                    break;
                case SimpleLambdaExpressionSyntax simpleLambda:
                    plan = BuildLambdaPlan(new[] { simpleLambda.Parameter }, simpleLambda.Body, attr, element, loopVars, simpleLambda.AsyncKeyword != default);
                    break;
                case AnonymousMethodExpressionSyntax:
                    throw Error(element.Line, $"Anonymous method event handlers are not supported on <{element.Tag}>; use a zero-argument lambda such as '() => Handler()'.");
                case AssignmentExpressionSyntax:
                case InvocationExpressionSyntax:
                case MemberAccessExpressionSyntax:
                {
                    EnsureNoLoopCapture(parsed, loopVars, element, attr);
                    string effectiveText;
                    if (parsed is AssignmentExpressionSyntax assignment
                        && TryGetDiscardAssignment(assignment, out ExpressionSyntax? discarded))
                    {
                        effectiveText = discarded!.WithoutTrivia().ToString();
                    }
                    else if (parsed is MemberAccessExpressionSyntax)
                    {
                        // Method group (e.g. Store.ClearFilters) -> invoke it like TemplateLowering does.
                        effectiveText = parsed.WithoutTrivia().ToString() + "()";
                    }
                    else
                    {
                        effectiveText = parsed.WithoutTrivia().ToString();
                    }
                    plan = new WrapperPlan
                    {
                        Id = _plans.Count,
                        Line = element.Line,
                        Tag = element.Tag,
                        AttrName = attr.Name,
                        IsBlock = false,
                        ProbeBody = effectiveText,
                        ProbeUsesFuncTask = false,
                        EffectiveExpressionText = effectiveText,
                    };
                    break;
                }
                default:
                    throw Error(element.Line, $"Unsupported component event expression '{attr.Name}=\"{handler}\"' on <{element.Tag}>. Component events support a plain method name, a lambda such as () => Handler(), async () => {{ ... }} or (e) => Handler(e), or a method call such as Handler('x').");
            }

            plan.EventName = attr.Name[3..];
            plan.ComponentTag = element.Tag;
            if (_componentTypeNames != null && _componentTypeNames.TryGetValue(element.Tag, out string? componentTypeName))
            {
                plan.ComponentTypeName = componentTypeName;
            }
            plan.Name = $"__evt_c{plan.Id}";
            _plans.Add(plan);
            return plan.Name;
        }

        private WrapperPlan BuildLambdaPlan(
            IEnumerable<ParameterSyntax> parameters,
            CSharpSyntaxNode body,
            MarkupAttr attr,
            MarkupElement element,
            IReadOnlyList<string> loopVars,
            bool explicitAsync)
        {
            List<ParameterSyntax> paramList = parameters.ToList();
            if (paramList.Count > 1)
            {
                throw Error(element.Line, $"Component event lambda handlers with more than one parameter are not supported yet on <{element.Tag}>.");
            }
            string? paramName = null;
            string? explicitType = null;
            if (paramList.Count == 1)
            {
                paramName = paramList[0].Identifier.Text;
                if (paramList[0].Type != null) explicitType = paramList[0].Type!.WithoutTrivia().ToString();
            }

            if (body is BlockSyntax block)
            {
                EnsureNoLoopCapture(block, loopVars, element, attr);
                bool hasAwait = block.DescendantNodes().OfType<AwaitExpressionSyntax>().Any();
                return new WrapperPlan
                {
                    Id = _plans.Count,
                    Line = element.Line,
                    Tag = element.Tag,
                    AttrName = attr.Name,
                    IsBlock = true,
                    IsAsyncBlock = explicitAsync || hasAwait,
                    IsAsyncExplicit = explicitAsync,
                    ProbeBody = block.ToString(),
                    ProbeUsesFuncTask = explicitAsync || hasAwait,
                    ParameterName = paramName,
                    ExplicitParameterType = explicitType,
                };
            }
            if (body is ExpressionSyntax expr)
            {
                EnsureNoLoopCapture(expr, loopVars, element, attr);
                bool discard = TryGetDiscardAssignment(expr, out ExpressionSyntax? inner);
                string effectiveText = discard ? inner!.WithoutTrivia().ToString() : expr.WithoutTrivia().ToString();
                return new WrapperPlan
                {
                    Id = _plans.Count,
                    Line = element.Line,
                    Tag = element.Tag,
                    AttrName = attr.Name,
                    IsBlock = false,
                    IsAsyncExplicit = explicitAsync,
                    ProbeBody = explicitAsync ? "{ " + effectiveText + "; }" : effectiveText,
                    ProbeUsesFuncTask = explicitAsync,
                    Discard = discard,
                    EffectiveExpressionText = effectiveText,
                    ParameterName = paramName,
                    ExplicitParameterType = explicitType,
                };
            }
            throw Error(element.Line, $"Unsupported component event lambda body on <{element.Tag}>.");
        }

        private void ResolveParameterTypes()
        {
            foreach (WrapperPlan plan in _plans)
            {
                if (plan.ParameterName == null) continue;
                if (_eventDetails == null || string.IsNullOrEmpty(plan.ComponentTypeName))
                {
                    throw Error(plan.Line, $"Cannot infer the event detail type for lambda parameter '{plan.ParameterName}' on <{plan.Tag}> ({plan.AttrName}); the child component class is unknown. Use a zero-argument lambda or a plain method name.");
                }
                ComponentEventDetailInfo info = _eventDetails.Resolve(plan.ComponentTypeName!, plan.EventName!);
                if (!info.Known)
                {
                    throw Error(plan.Line, $"Cannot infer the event detail type for lambda parameter '{plan.ParameterName}' on <{plan.Tag}> ({plan.AttrName}): {info.Reason} Use a zero-argument lambda or a plain method name, or call TriggerEvent(\"{plan.EventName}\", value) with a literal event name in the component.");
                }
                if (!info.Supported || string.IsNullOrEmpty(info.CSharpTypeSyntax))
                {
                    throw Error(plan.Line, $"Cannot use lambda parameter '{plan.ParameterName}' on <{plan.Tag}> ({plan.AttrName}): event '{plan.EventName}' emits {info.DetailSummary}, which is not supported as a component event detail type. Use a zero-argument lambda or a plain method name.");
                }
                if (!string.IsNullOrEmpty(plan.ExplicitParameterType))
                {
                    string explicitNormalized = NormalizeTypeName(plan.ExplicitParameterType!);
                    bool matches = info.TypeAliases.Any(alias => NormalizeTypeName(alias) == explicitNormalized);
                    if (!matches)
                    {
                        throw Error(plan.Line, $"Explicit lambda parameter type '{plan.ExplicitParameterType}' on <{plan.Tag}> ({plan.AttrName}) does not match the inferred detail type '{info.CSharpTypeSyntax}' of event '{plan.EventName}'.");
                    }
                }
                plan.WrapperParameterType = info.CSharpTypeSyntax;
            }
        }

        private static string NormalizeTypeName(string name)
        {
            string normalized = name.Trim();
            if (normalized.StartsWith("global::", StringComparison.Ordinal)) normalized = normalized["global::".Length..];
            return normalized.Replace(" ", string.Empty);
        }

        private void EnsureNoLoopCapture(SyntaxNode node, IReadOnlyList<string> loopVars, MarkupElement element, MarkupAttr attr)
        {
            if (loopVars.Count == 0) return;
            var loopSet = new HashSet<string>(loopVars, StringComparer.Ordinal);
            foreach (IdentifierNameSyntax identifier in node.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>())
            {
                if (!IsIdentifierReference(identifier)) continue;
                string name = identifier.Identifier.Text;
                if (loopSet.Contains(name))
                {
                    throw Error(element.Line, $"Component event handler '{attr.Name}' on <{element.Tag}> references @foreach iteration variable '{name}', which cannot be captured by a generated wrapper method yet; move the handler into a component method.");
                }
            }
        }

        /// <summary>
        /// AwAUI markup often embeds JS-style single-quoted string literals inside double-quoted attribute
        /// values (e.g. <c>@onpick="() =&gt; OnPick('stat')"</c>). C# string literals need double quotes,
        /// so rewrite single-quoted literals (outside double-quoted strings) into C# strings.
        /// </summary>
        private static string NormalizeSingleQuotedStrings(string text)
        {
            if (text.IndexOf('\'') < 0) return text;
            var sb = new StringBuilder(text.Length + 4);
            int i = 0;
            while (i < text.Length)
            {
                char c = text[i];
                if (c == '"')
                {
                    sb.Append(c);
                    i++;
                    while (i < text.Length)
                    {
                        char d = text[i];
                        sb.Append(d);
                        i++;
                        if (d == '\\' && i < text.Length)
                        {
                            sb.Append(text[i]);
                            i++;
                            continue;
                        }
                        if (d == '"') break;
                    }
                    continue;
                }
                if (c == '\'')
                {
                    int j = i + 1;
                    var content = new StringBuilder();
                    bool closed = false;
                    while (j < text.Length)
                    {
                        char d = text[j];
                        if (d == '\\' && j + 1 < text.Length)
                        {
                            char next = text[j + 1];
                            if (next == '\'')
                            {
                                content.Append('\'');
                            }
                            else
                            {
                                content.Append(d).Append(next);
                            }
                            j += 2;
                            continue;
                        }
                        if (d == '\'')
                        {
                            closed = true;
                            j++;
                            break;
                        }
                        if (d == '"') content.Append("\\\"");
                        else content.Append(d);
                        j++;
                    }
                    if (closed)
                    {
                        sb.Append('"').Append(content).Append('"');
                        i = j;
                        continue;
                    }
                }
                sb.Append(c);
                i++;
            }
            return sb.ToString();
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

        private static bool IsIdentifierReference(IdentifierNameSyntax node)
        {
            SyntaxNode? parent = node.Parent;
            if (parent is MemberAccessExpressionSyntax member && member.Name == node) return false;
            if (parent is QualifiedNameSyntax qualified && qualified.Right == node) return false;
            if (parent is NameColonSyntax nameColon && nameColon.Name == node) return false;
            if (parent is NameEqualsSyntax nameEquals && nameEquals.Name == node) return false;
            if (parent is AnonymousObjectMemberDeclaratorSyntax anonymous && anonymous.NameEquals?.Name == node) return false;
            if (parent is MemberBindingExpressionSyntax) return false;
            if (parent is InvocationExpressionSyntax invocation && invocation.Expression == node)
            {
                // Could be a method group or a delegate invocation; both reference the identifier.
                return true;
            }
            if (parent is AssignmentExpressionSyntax assignment)
            {
                if (assignment.Left == node && assignment.Parent is InitializerExpressionSyntax) return false;
                if (assignment.Left == node && assignment.Parent is AnonymousObjectMemberDeclaratorSyntax) return false;
            }
            return true;
        }

        private void EnsurePartialClass()
        {
            var parseOptions = CSharpTranspiler.ParseOptions;
            foreach (CSharpSourceFile source in _baseSources)
            {
                SyntaxNode root = CSharpSyntaxTree.ParseText(source.Text, parseOptions).GetRoot();
                foreach (TypeDeclarationSyntax typeDecl in root.DescendantNodes().OfType<TypeDeclarationSyntax>())
                {
                    if (!string.Equals(typeDecl.Identifier.ValueText, _className, StringComparison.Ordinal)) continue;
                    if (typeDecl.Modifiers.Any(SyntaxKind.PartialKeyword)) continue;
                    // Only declarations in the same namespace matter.
                    string? ns = NamespaceOf(typeDecl);
                    if (!string.Equals(ns, _ns, StringComparison.Ordinal)) continue;
                    WrapperPlan first = _plans[0];
                    throw Error(first.Line, $"Component event expression '{first.AttrName}' on <{first.Tag}> requires C# component '{_componentFullName}' to be declared partial (add the 'partial' modifier to class {_className}).");
                }
            }
        }

        private static string? NamespaceOf(SyntaxNode node)
        {
            var parts = new List<string>();
            for (SyntaxNode? current = node.Parent; current != null; current = current.Parent)
            {
                if (current is BaseNamespaceDeclarationSyntax ns)
                {
                    parts.Insert(0, ns.Name.ToString());
                }
                if (current is TypeDeclarationSyntax nested)
                {
                    parts.Insert(0, nested.Identifier.ValueText);
                }
            }
            if (parts.Count == 0) return null;
            return string.Join(".", parts);
        }

        private string BuildProbeSource()
        {
            var sb = new StringBuilder();
            sb.AppendLine("// Generated component event probe — do not edit by hand.");
            foreach (string usingLine in _usings) sb.Append("using ").Append(usingLine).AppendLine(";");
            sb.AppendLine();
            sb.Append("namespace ").Append(_ns).AppendLine(";");
            sb.AppendLine();
            sb.Append("public partial class ").Append(_className).AppendLine();
            sb.AppendLine("{");
            sb.AppendLine("    void __awa2wx_probe_component_events()");
            sb.AppendLine("    {");
            foreach (WrapperPlan plan in _plans)
            {
                AppendLineDirective(sb, plan.Line);
                string paramList = plan.ParameterName == null ? "()" : "(" + plan.WrapperParameterType + " " + plan.ParameterName + ")";
                if (plan.ProbeUsesFuncTask)
                {
                    string funcType = plan.ParameterName == null
                        ? "System.Func<System.Threading.Tasks.Task>"
                        : "System.Func<" + plan.WrapperParameterType + ", System.Threading.Tasks.Task>";
                    sb.Append("        ").Append(funcType).Append(" __act").Append(plan.Id).Append(" = async ").Append(paramList).Append(" => ").Append(plan.ProbeBody).AppendLine(";");
                }
                else
                {
                    string actionType = plan.ParameterName == null ? "System.Action" : "System.Action<" + plan.WrapperParameterType + ">";
                    sb.Append("        ").Append(actionType).Append(" __act").Append(plan.Id).Append(" = ").Append(paramList).Append(" => ").Append(plan.ProbeBody).AppendLine(";");
                }
                sb.AppendLine("#line hidden");
            }
            sb.AppendLine("    }");
            sb.AppendLine("}");
            return sb.ToString();
        }

        private void ResolvePlanTypes()
        {
            string probeSource = BuildProbeSource();
            CSharpParseOptions parseOptions = CSharpTranspiler.ParseOptions;
            var trees = new List<SyntaxTree>();
            foreach (CSharpSourceFile source in _baseSources)
            {
                SyntaxTree sourceTree = CSharpSyntaxTree.ParseText(source.Text, parseOptions, source.Path, Encoding.UTF8);
                trees.Add(sourceTree);
            }
            SyntaxTree preludeTree = CSharpSyntaxTree.ParseText(CSharpTranspiler.PreludeText, parseOptions, "__awa2wx_prelude__.cs", Encoding.UTF8);
            trees.Add(preludeTree);
            string probePath = "__awa2wx_component_event_probe__.g.cs";
            SyntaxTree probeTree = CSharpSyntaxTree.ParseText(probeSource, parseOptions, probePath, Encoding.UTF8);
            trees.Add(probeTree);

            CSharpCompilation compilation = CSharpTranspiler.CreateCompilation("Awa2WxComponentEventProbe", trees);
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
                if (span.IsValid && !string.IsNullOrEmpty(span.Path))
                {
                    throw new CompileException($"{span.Path}:{span.StartLinePosition.Line + 1}: {first.GetMessage()} [{first.Id}]");
                }
                FileLinePositionSpan raw = first.Location.GetLineSpan();
                throw Error(_plans[0].Line, $"Component event expression on <{_plans[0].Tag}> failed to compile: {first.GetMessage()} [{first.Id}]");
            }

            SyntaxNode root = probeTree.GetRoot();
            SemanticModel model = compilation.GetSemanticModel(probeTree);
            var declarators = new Dictionary<string, VariableDeclaratorSyntax>(StringComparer.Ordinal);
            foreach (VariableDeclaratorSyntax declarator in root.DescendantNodes().OfType<VariableDeclaratorSyntax>())
            {
                declarators[declarator.Identifier.Text] = declarator;
            }
            foreach (WrapperPlan plan in _plans)
            {
                string probeVar = "__act" + plan.Id;
                if (!declarators.TryGetValue(probeVar, out VariableDeclaratorSyntax? declarator)
                    || declarator.Initializer?.Value is not LambdaExpressionSyntax lambda)
                {
                    throw Error(plan.Line, $"Could not resolve component event expression on <{plan.Tag}>.");
                }
                if (plan.IsBlock)
                {
                    plan.IsTask = plan.IsAsyncBlock;
                    continue;
                }
                if (lambda.Body is ExpressionSyntax lambdaBody)
                {
                    ExpressionSyntax effective = lambdaBody;
                    if (TryGetDiscardAssignment(lambdaBody, out ExpressionSyntax? inner)) effective = inner!;
                    ITypeSymbol? type = model.GetTypeInfo(effective).Type ?? model.GetTypeInfo(effective).ConvertedType;
                    plan.IsTask = IsTaskLike(type);
                }
            }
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

        private string BuildGeneratedSource()
        {
            var sb = new StringBuilder();
            sb.Append("// Generated by awa2wx from ").Append(_path).AppendLine(" — component event wrappers (do not edit).");
            foreach (string usingLine in _usings) sb.Append("using ").Append(usingLine).AppendLine(";");
            sb.AppendLine();
            sb.Append("namespace ").Append(_ns).AppendLine(";");
            sb.AppendLine();
            sb.Append("public partial class ").Append(_className).AppendLine();
            sb.AppendLine("{");
            foreach (WrapperPlan plan in _plans)
            {
                string signature = plan.Name + "(" + (plan.ParameterName == null ? string.Empty : plan.WrapperParameterType + " " + plan.ParameterName) + ")";
                AppendLineDirective(sb, plan.Line);
                if (plan.IsBlock)
                {
                    string returnType = plan.IsAsyncBlock ? "async System.Threading.Tasks.Task" : "void";
                    sb.Append("    public ").Append(returnType).Append(' ').Append(signature).AppendLine();
                    sb.Append("    ").AppendLine(plan.ProbeBody);
                }
                else if (plan.IsAsyncExplicit)
                {
                    sb.Append("    public async System.Threading.Tasks.Task ").Append(signature).AppendLine();
                    sb.AppendLine("    {");
                    sb.Append("        ").Append(plan.EffectiveExpressionText).AppendLine(";");
                    sb.AppendLine("    }");
                }
                else if (plan.IsTask)
                {
                    sb.Append("    public System.Threading.Tasks.Task ").Append(signature).AppendLine();
                    sb.AppendLine("    {");
                    sb.Append("        return ").Append(plan.EffectiveExpressionText).AppendLine(";");
                    sb.AppendLine("    }");
                }
                else
                {
                    sb.Append("    public void ").Append(signature).AppendLine();
                    sb.AppendLine("    {");
                    sb.Append("        ").Append(plan.EffectiveExpressionText).AppendLine(";");
                    sb.AppendLine("    }");
                }
                sb.AppendLine("#line hidden");
                sb.AppendLine();
            }
            sb.AppendLine("}");
            sb.AppendLine("#line default");
            return sb.ToString();
        }

        private void AppendLineDirective(StringBuilder sb, int line)
        {
            sb.Append("#line ").Append(line).Append(" \"").Append(_path.Replace("\\", "\\\\").Replace("\"", "\\\"")).AppendLine("\"");
        }

        private CompileException Error(int line, string message)
        {
            return new CompileException($"{_path}:{line}: {message}");
        }

        private sealed class WrapperPlan
        {
            public int Id;
            public string Name = string.Empty;
            public int Line;
            public string Tag = string.Empty;
            public string AttrName = string.Empty;
            public bool IsBlock;
            public bool IsAsyncBlock;
            public bool IsAsyncExplicit;
            public string? ParameterName;
            public string? ExplicitParameterType;
            public string WrapperParameterType = string.Empty;
            public string? EventName;
            public string? ComponentTag;
            public string? ComponentTypeName;
            public bool IsTask;
            public bool ProbeUsesFuncTask;
            public bool Discard;
            public string ProbeBody = string.Empty;
            public string EffectiveExpressionText = string.Empty;
        }
    }
}

internal sealed class ComponentEventDetailInfo
{
    public bool Known { get; init; }
    public bool Supported { get; init; }
    public string? CSharpTypeSyntax { get; init; }
    public string DetailSummary { get; init; } = string.Empty;
    public string Reason { get; init; } = string.Empty;
    public List<string> TypeAliases { get; init; } = new();
}

/// <summary>
/// Infers the payload type of a component event by scanning the child component's C# class
/// for <c>TriggerEvent("name", payload)</c> calls and resolving the payload expression with Roslyn.
/// </summary>
internal sealed class ComponentEventDetailResolver
{
    private readonly IReadOnlyList<CSharpSourceFile> _sources;
    private readonly IReadOnlyDictionary<string, string> _componentTypes;
    private readonly Dictionary<(string Component, string Event), ComponentEventDetailInfo> _cache = new();
    private CSharpCompilation? _compilation;
    private List<SyntaxTree>? _trees;

    public ComponentEventDetailResolver(IReadOnlyList<CSharpSourceFile> sources, IReadOnlyDictionary<string, string> componentTypes)
    {
        _sources = sources;
        _componentTypes = componentTypes;
    }

    private void EnsureCompilation()
    {
        if (_compilation != null) return;
        CSharpParseOptions parseOptions = CSharpTranspiler.ParseOptions;
        var trees = new List<SyntaxTree>();
        foreach (CSharpSourceFile source in _sources)
        {
            trees.Add(CSharpSyntaxTree.ParseText(source.Text, parseOptions, source.Path, Encoding.UTF8));
        }
        trees.Add(CSharpSyntaxTree.ParseText(CSharpTranspiler.PreludeText, parseOptions, "__awa2wx_prelude__.cs", Encoding.UTF8));
        _trees = trees;
        _compilation = CSharpTranspiler.CreateCompilation("Awa2WxComponentEventDetails", trees);
    }

    public ComponentEventDetailInfo Resolve(string tagOrType, string eventName)
    {
        string componentType = _componentTypes.TryGetValue(tagOrType, out string? mapped) ? mapped : tagOrType;
        var key = (componentType, eventName);
        if (_cache.TryGetValue(key, out ComponentEventDetailInfo? cached)) return cached;
        ComponentEventDetailInfo info = ResolveCore(componentType, eventName);
        _cache[key] = info;
        return info;
    }

    private ComponentEventDetailInfo ResolveCore(string componentType, string eventName)
    {
        EnsureCompilation();
        TypeDeclarationSyntax? target = null;
        SyntaxTree? targetTree = null;
        foreach (SyntaxTree tree in _trees!)
        {
            foreach (TypeDeclarationSyntax decl in tree.GetRoot().DescendantNodes().OfType<TypeDeclarationSyntax>())
            {
                if (string.Equals(GetTypeFullName(decl), componentType, StringComparison.Ordinal))
                {
                    target = decl;
                    targetTree = tree;
                    break;
                }
            }
            if (target != null) break;
        }
        if (target == null || targetTree == null)
        {
            return new ComponentEventDetailInfo
            {
                Known = false,
                Reason = $"component class '{componentType}' was not found in the compiled C# sources.",
            };
        }

        SemanticModel model = _compilation!.GetSemanticModel(targetTree);
        var payloads = new List<ExpressionSyntax?>();
        bool hasDynamicName = false;
        foreach (InvocationExpressionSyntax invocation in target.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (!IsTriggerEventInvocation(invocation)) continue;
            var args = invocation.ArgumentList.Arguments;
            if (args.Count == 0 || args.Count > 2)
            {
                hasDynamicName = true;
                continue;
            }
            if (args[0].Expression is not LiteralExpressionSyntax literal
                || !literal.IsKind(SyntaxKind.StringLiteralExpression)
                || literal.Token.Value is not string name)
            {
                hasDynamicName = true;
                continue;
            }
            if (!string.Equals(name, eventName, StringComparison.Ordinal)) continue;
            payloads.Add(args.Count == 2 ? args[1].Expression : null);
        }

        if (payloads.Count == 0)
        {
            string reason = hasDynamicName
                ? "the component calls TriggerEvent with a non-literal event name, so the payload type cannot be determined statically."
                : $"event '{eventName}' is not triggered via TriggerEvent(\"{eventName}\", ...) in component class '{componentType}'.";
            return new ComponentEventDetailInfo { Known = false, Reason = reason };
        }

        if (payloads.All(p => p == null))
        {
            return new ComponentEventDetailInfo
            {
                Known = true,
                Supported = true,
                CSharpTypeSyntax = "object",
                DetailSummary = "no payload (object)",
                TypeAliases = new List<string> { "object", "Object", "System.Object" },
            };
        }
        if (payloads.Any(p => p == null))
        {
            return new ComponentEventDetailInfo
            {
                Known = true,
                Supported = false,
                DetailSummary = "both payload and payload-less events",
            };
        }

        ITypeSymbol? commonType = null;
        var distinct = new List<ITypeSymbol>();
        foreach (ExpressionSyntax? payload in payloads)
        {
            TypeInfo typeInfo = model.GetTypeInfo(payload!);
            ITypeSymbol? type = typeInfo.Type ?? typeInfo.ConvertedType;
            if (type == null || type.TypeKind == TypeKind.Error)
            {
                return new ComponentEventDetailInfo
                {
                    Known = true,
                    Supported = false,
                    DetailSummary = "an expression whose type could not be resolved",
                };
            }
            if (commonType == null)
            {
                commonType = type;
                distinct.Add(type);
            }
            else if (!SymbolEqualityComparer.Default.Equals(commonType, type))
            {
                if (!distinct.Any(t => SymbolEqualityComparer.Default.Equals(t, type))) distinct.Add(type);
            }
        }
        if (distinct.Count != 1 || commonType == null)
        {
            string names = string.Join(", ", distinct.Select(t => t.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)));
            return new ComponentEventDetailInfo
            {
                Known = true,
                Supported = false,
                DetailSummary = "multiple payload types (" + names + ")",
            };
        }

        return MapType(commonType);
    }

    private ComponentEventDetailInfo MapType(ITypeSymbol type)
    {
        string? keyword = type.SpecialType switch
        {
            SpecialType.System_String => "string",
            SpecialType.System_Boolean => "bool",
            SpecialType.System_Int32 => "int",
            SpecialType.System_Int64 => "long",
            SpecialType.System_Int16 => "short",
            SpecialType.System_Byte => "byte",
            SpecialType.System_SByte => "sbyte",
            SpecialType.System_UInt32 => "uint",
            SpecialType.System_UInt64 => "ulong",
            SpecialType.System_UInt16 => "ushort",
            SpecialType.System_Double => "double",
            SpecialType.System_Single => "float",
            SpecialType.System_Decimal => "decimal",
            SpecialType.System_Char => "char",
            SpecialType.System_Object => "object",
            _ => null,
        };
        if (keyword != null)
        {
            string display = type.ToDisplayString();
            var aliases = new List<string> { keyword, display };
            string simpleDisplay = display.StartsWith("System.", StringComparison.Ordinal) ? display["System.".Length..] : display;
            aliases.Add(simpleDisplay);
            return new ComponentEventDetailInfo
            {
                Known = true,
                Supported = true,
                CSharpTypeSyntax = keyword,
                DetailSummary = keyword,
                TypeAliases = aliases,
            };
        }
        if (type.TypeKind == TypeKind.Enum)
        {
            string full = type.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat);
            return new ComponentEventDetailInfo
            {
                Known = true,
                Supported = true,
                CSharpTypeSyntax = "global::" + full,
                DetailSummary = full,
                TypeAliases = new List<string> { type.Name, full, "global::" + full },
            };
        }
        if (type is INamedTypeSymbol named
            && !named.IsGenericType
            && named.DeclaringSyntaxReferences.Length > 0
            && named.TypeKind is TypeKind.Class or TypeKind.Struct)
        {
            string full = named.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat);
            return new ComponentEventDetailInfo
            {
                Known = true,
                Supported = true,
                CSharpTypeSyntax = "global::" + full,
                DetailSummary = full,
                TypeAliases = new List<string> { named.Name, full, "global::" + full },
            };
        }
        return new ComponentEventDetailInfo
        {
            Known = true,
            Supported = false,
            DetailSummary = type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat),
        };
    }

    private static bool IsTriggerEventInvocation(InvocationExpressionSyntax invocation)
    {
        return invocation.Expression switch
        {
            IdentifierNameSyntax id => id.Identifier.ValueText == "TriggerEvent",
            MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText == "TriggerEvent",
            MemberBindingExpressionSyntax binding => binding.Name.Identifier.ValueText == "TriggerEvent",
            _ => false,
        };
    }

    private static string GetTypeFullName(TypeDeclarationSyntax decl)
    {
        var parts = new List<string>();
        for (SyntaxNode? current = decl; current != null; current = current.Parent)
        {
            if (current is TypeDeclarationSyntax typeDecl)
            {
                parts.Insert(0, typeDecl.Identifier.ValueText);
            }
            else if (current is BaseNamespaceDeclarationSyntax ns)
            {
                parts.Insert(0, ns.Name.ToString());
            }
        }
        return string.Join(".", parts);
    }
}
