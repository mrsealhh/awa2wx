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
        bool hasCSharpComponent)
    {
        var lowerer = new Lowerer(document, componentFullName, markupRelativePath, baseSources, projectUsings, componentTags, hasCSharpComponent);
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

        public Lowerer(
            AwauiDocument document,
            string componentFullName,
            string markupRelativePath,
            IReadOnlyList<CSharpSourceFile> baseSources,
            IEnumerable<string>? projectUsings,
            IReadOnlyCollection<string> componentTags,
            bool hasCSharpComponent)
        {
            _document = document;
            _componentFullName = componentFullName.Trim();
            _path = markupRelativePath.Replace('\\', '/');
            _baseSources = baseSources;
            _componentTags = componentTags;
            _hasCSharp = hasCSharpComponent;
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
                    if (parenLambda.AsyncKeyword != default)
                    {
                        throw Error(element.Line, $"Async component event lambdas are not supported yet on <{element.Tag}>; use '() => _ = AsyncCall()' or move the logic into an async component method.");
                    }
                    plan = BuildLambdaPlan(parenLambda.ParameterList.Parameters, parenLambda.Body, attr, element, loopVars);
                    break;
                case SimpleLambdaExpressionSyntax simpleLambda:
                    if (simpleLambda.AsyncKeyword != default)
                    {
                        throw Error(element.Line, $"Async component event lambdas are not supported yet on <{element.Tag}>; use a zero-argument lambda or move the logic into an async component method.");
                    }
                    plan = BuildLambdaPlan(new[] { simpleLambda.Parameter }, simpleLambda.Body, attr, element, loopVars);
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
                    throw Error(element.Line, $"Unsupported component event expression '{attr.Name}=\"{handler}\"' on <{element.Tag}>. Component events support a plain method name, a zero-argument lambda such as () => Handler() or () => _ = AsyncCall(), or a method call such as Handler('x').");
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
            IReadOnlyList<string> loopVars)
        {
            List<ParameterSyntax> paramList = parameters.ToList();
            if (paramList.Count > 1)
            {
                throw Error(element.Line, $"Component event lambda handlers with more than one parameter are not supported yet on <{element.Tag}>.");
            }
            if (paramList.Count == 1)
            {
                string paramName = paramList[0].Identifier.Text;
                throw Error(element.Line, $"Component event lambda parameter '{paramName}' is not supported yet on <{element.Tag}> ({attr.Name}). Use a zero-argument lambda such as () => Handler() or () => _ = AsyncCall(); read event data in the component method.");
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
                    IsAsyncBlock = hasAwait,
                    ProbeBody = block.ToString(),
                    ProbeUsesFuncTask = hasAwait,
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
                    ProbeBody = effectiveText,
                    ProbeUsesFuncTask = false,
                    Discard = discard,
                    EffectiveExpressionText = effectiveText,
                };
            }
            throw Error(element.Line, $"Unsupported component event lambda body on <{element.Tag}>.");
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
                if (plan.ProbeUsesFuncTask)
                {
                    sb.Append("        System.Func<System.Threading.Tasks.Task> __act").Append(plan.Id).Append(" = async () => ").Append(plan.ProbeBody).AppendLine(";");
                }
                else
                {
                    sb.Append("        System.Action __act").Append(plan.Id).Append(" = () => ").Append(plan.ProbeBody).AppendLine(";");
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
                AppendLineDirective(sb, plan.Line);
                if (plan.IsBlock)
                {
                    string returnType = plan.IsAsyncBlock ? "async System.Threading.Tasks.Task" : "void";
                    sb.Append("    public ").Append(returnType).Append(' ').Append(plan.Name).AppendLine("()");
                    sb.Append("    ").AppendLine(plan.ProbeBody);
                }
                else if (plan.IsTask)
                {
                    sb.Append("    public System.Threading.Tasks.Task ").Append(plan.Name).AppendLine("()");
                    sb.AppendLine("    {");
                    sb.Append("        return ").Append(plan.EffectiveExpressionText).AppendLine(";");
                    sb.AppendLine("    }");
                }
                else
                {
                    sb.Append("    public void ").Append(plan.Name).AppendLine("()");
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
            public bool IsTask;
            public bool ProbeUsesFuncTask;
            public bool Discard;
            public string ProbeBody = string.Empty;
            public string EffectiveExpressionText = string.Empty;
        }
    }
}
