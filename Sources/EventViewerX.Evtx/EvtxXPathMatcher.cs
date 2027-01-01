using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using System.Xml.XPath;
using System.Xml.Xsl;

namespace EventViewerX.Evtx;

internal sealed class EvtxXPathMatcher {
    private readonly string _xpath;
    private readonly EvtxFieldFilter? _fieldFilter;
    private XPathExpression? _expression;

    internal EvtxXPathMatcher(string? xpath) {
        _xpath = string.IsNullOrWhiteSpace(xpath) ? "*" : xpath!.Trim();
        if (MatchesEveryRecord) {
            return;
        }
        // Loading the XPath engine takes longer than reading a small file, so it waits until a record needs it.
        // The field filter accepts only valid expressions. Any other one is checked here.
        _fieldFilter = EvtxFieldFilter.TryCreate(_xpath);
        if (_fieldFilter == null) {
            _expression = XPathEngine.Compile(_xpath);
        }
    }

    /// <summary>Gets whether the query has no filter.</summary>
    internal bool MatchesEveryRecord => _xpath == "*";

    /// <summary>Checks the System values that the filter names, without rendering the whole record.</summary>
    internal bool CanRejectBeforeRendering(EvtxBinXmlRenderer renderer) =>
        _fieldFilter?.SystemNames is { } names &&
        renderer.TryRenderSystem(names) &&
        _fieldFilter.IsRejectedBySystem(renderer.Projector);

    /// <summary>Tests the fields of a rendered record. Returns null when <see cref="IsMatch(XDocument)"/> has to decide.</summary>
    internal bool? IsMatch(EvtxEventProjector source) => MatchesEveryRecord ? true : _fieldFilter?.IsMatch(source);

    internal bool IsMatch(string xml) {
        return _xpath == "*" || IsMatch(SavedEventXmlProjector.ParseDocument(xml));
    }

    internal bool IsMatch(XDocument document) {
        if (_xpath == "*") {
            return true;
        }
        try {
            if (document.Root == null) {
                return false;
            }
            var namespaceFree = new XDocument(RemoveNamespaces(document.Root));
            XPathNavigator navigator = namespaceFree.CreateNavigator()!;
            object result = navigator.Evaluate((_expression ??= XPathEngine.Compile(_xpath)).Clone());
            return result switch {
                bool matched => matched,
                XPathNodeIterator nodes => nodes.MoveNext(),
                _ => false
            };
        } catch (XPathException exception) {
            throw new NotSupportedException(
                $"The portable EVTX reader cannot evaluate Windows-specific XPath '{_xpath}'. " +
                "Use a standard XPath 1.0 expression or the Windows Eventing API.",
                exception);
        }
    }

    // The engine compares exactly and Windows ignores the case of A to Z, so values and literals are both in lower case.
    private static XElement RemoveNamespaces(XElement element) => new(
        element.Name.LocalName,
        element.Attributes()
            .Where(static attribute => !attribute.IsNamespaceDeclaration)
            .GroupBy(static attribute => attribute.Name.LocalName, StringComparer.Ordinal)
            .Select(static group => new XAttribute(group.Key, WindowsTextComparer.ToLower(group.First().Value))),
        element.Nodes().Select(static node => node is XElement child
            ? RemoveNamespaces(child)
            : node is XText text ? new XText(WindowsTextComparer.ToLower(text.Value)) : node));

    /// <summary>Holds everything that only the XPath engine needs.</summary>
    private static class XPathEngine {
        // Quoted values come first, so text that looks like a comparison or a function stays text.
        private static readonly Regex LiteralNameOrTimeComparison = new(
            "(?<quote>['\"])(?<value>[^'\"]+)\\k<quote>\\s*(?<reversed>!=|>=|<=|>|<|=)\\s*@SystemTime(?![\\w.:-])|" +
            "(?<number>(?<![\\w.:-])(?:EventID|Version|Level|Task|Opcode|EventRecordID|@ProcessID|@ThreadID|@Qualifiers)\\s*(?:!=|>=|<=|>|<|=)\\s*)(?<quote>['\"])(?<value>[^'\"]*)\\k<quote>|" +
            "'[^']*'|\"[^\"]*\"|(?<name>(?<![\\w.:-])(?:local-)?name\\s*\\([^()'\"]*\\))|@SystemTime\\s*(?<operator>!=|>=|<=|>|<|=)\\s*(?<quote>['\"])(?<value>[^'\"]+)\\k<quote>",
            RegexOptions.CultureInvariant);
        private static readonly EventXPathContext Context = new();

        internal static XPathExpression Compile(string xpath) {
            try {
                string portableXPath = LiteralNameOrTimeComparison.Replace(xpath, static match => {
                    if (match.Groups["name"].Success) {
                        // The names of elements keep their case in the document, and the text they are compared with does not.
                        return $"translate({match.Value}, 'ABCDEFGHIJKLMNOPQRSTUVWXYZ', 'abcdefghijklmnopqrstuvwxyz')";
                    }
                    if (match.Groups["number"].Success) {
                        // The document has these values as decimal text, so '0x10' has to become 16. The names are also free for other data.
                        return WindowsQueryValue.TryReadNumber(match.Groups["value"].Value, out decimal number) && match.Groups["value"].Length > 0
                            ? match.Groups["number"].Value + number.ToString(CultureInfo.InvariantCulture)
                            : WindowsTextComparer.ToLower(match.Value, match.Groups["number"].Length);
                    }
                    if (!match.Groups["quote"].Success) {
                        return WindowsTextComparer.ToLower(match.Value);
                    }
                    // The time of the event comes first in the function, so a time in front of it turns the comparison around.
                    string comparison = match.Groups["reversed"].Success
                        ? match.Groups["reversed"].Value.Replace('<', '\0').Replace('>', '<').Replace('\0', '>')
                        : match.Groups["operator"].Value;
                    string quote = match.Groups["quote"].Value;
                    string value = match.Groups["value"].Value;
                    return $"evx:compare-time(@SystemTime, {quote}{value}{quote}, '{comparison}')";
                });
                XPathExpression expression = XPathExpression.Compile(portableXPath);
                expression.SetContext(Context);
                return expression;
            } catch (XPathException exception) {
                throw new NotSupportedException(
                    $"The portable EVTX reader does not support XPath '{xpath}'. " +
                    "Use a standard XPath 1.0 expression or the Windows Eventing API.",
                    exception);
            }
        }
    }

    private sealed class EventXPathContext : XsltContext {
        private static readonly EventTimeComparisonFunction TimeComparison = new();

        internal EventXPathContext() : base(new NameTable()) {
            AddNamespace("evx", "urn:eventviewerx:xpath");
        }

        public override bool Whitespace => true;

        public override int CompareDocument(string baseUri, string nextBaseUri) =>
            string.CompareOrdinal(baseUri, nextBaseUri);

        public override bool PreserveWhitespace(XPathNavigator node) => true;

        public override IXsltContextFunction ResolveFunction(
            string prefix,
            string name,
            XPathResultType[] argumentTypes) {

            if (prefix == "evx" && name == "compare-time" && argumentTypes.Length == 3) {
                return TimeComparison;
            }
            throw new XPathException($"Unsupported portable XPath function '{prefix}:{name}'.");
        }

        public override IXsltContextVariable ResolveVariable(string prefix, string name) =>
            throw new XPathException($"Unsupported portable XPath variable '{prefix}:{name}'.");
    }

    private sealed class EventTimeComparisonFunction : IXsltContextFunction {
        private static readonly XPathResultType[] Parameters = {
            XPathResultType.NodeSet,
            XPathResultType.String,
            XPathResultType.String
        };

        public int Minargs => 3;
        public int Maxargs => 3;
        public XPathResultType ReturnType => XPathResultType.Boolean;
        public XPathResultType[] ArgTypes => Parameters;

        public object Invoke(XsltContext xsltContext, object[] args, XPathNavigator docContext) {
            if (args[0] is not XPathNodeIterator values || !values.MoveNext()) {
                return false;
            }
            // The document has it in lower case.
            string actualText = values.Current?.Value.ToUpperInvariant() ?? string.Empty;
            string expectedText = Convert.ToString(args[1], CultureInfo.InvariantCulture) ?? string.Empty;
            string comparison = Convert.ToString(args[2], CultureInfo.InvariantCulture) ?? string.Empty;
            return WindowsQueryValue.TryReadTime(actualText, out DateTime actual) &&
                WindowsQueryValue.TryReadTime(expectedText, out DateTime expected) &&
                WindowsQueryValue.Matches(WindowsQueryValue.CompareTime(actual, expected), comparison);
        }
    }
}
