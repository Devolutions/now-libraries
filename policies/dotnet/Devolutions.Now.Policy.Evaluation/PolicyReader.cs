namespace Devolutions.Now.Policy.Evaluation;

/// <summary>Reads and validates a policy document (§document, §errors).</summary>
public static class PolicyReader
{
    /// <summary>The largest document, in bytes, counting a byte order mark (§json).</summary>
    internal const int MaxDocumentSize = 4 * 1024 * 1024;

    private const string SupportedFormatVersion = "2.0.0";

    // A document with several defects reports a subset of its errors (§errors), so the report stays small whatever the document.
    private const int MaxErrors = 100;

    /// <summary>Reads the bytes of a policy document.</summary>
    /// <param name="bytes">The document, as UTF-8 with or without a byte order mark.</param>
    /// <returns>The policy when the document is valid, and otherwise its validation errors, which are never empty.</returns>
    public static PolicyReadResult Read(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length > MaxDocumentSize)
        {
            return Fail(ErrorCode.DocumentTooLarge, string.Empty);
        }

        ParsedJson? document = JsonReader.Read(bytes);
        if (document is null || document.Value.Kind != JsonKind.Object)
        {
            return Fail(ErrorCode.MalformedDocument, string.Empty);
        }

        if (document.FirstDuplicateKeyPointer is { } duplicate)
        {
            return Fail(ErrorCode.DuplicateKey, duplicate);
        }

        Validator validator = new();
        Members top = new(document.Value, string.Empty);

        if (top.Get("PolicyFormatVersion") is not { } formatVersion)
        {
            validator.Error(ErrorCode.MissingKey, top.MemberPointer("PolicyFormatVersion"));
            return new PolicyReadResult(null, validator.Errors);
        }

        if (formatVersion.Value.Kind != JsonKind.String || !string.Equals(formatVersion.Value.Text, SupportedFormatVersion, StringComparison.Ordinal))
        {
            validator.Error(ErrorCode.UnsupportedFormatVersion, formatVersion.Pointer);
            return new PolicyReadResult(null, validator.Errors);
        }

        Policy? policy;
        try
        {
            policy = validator.ReadPolicy(top);
        }
        catch (ErrorLimitReachedException)
        {
            policy = null;
        }

        return validator.Errors.Count == 0 && policy is not null
            ? new PolicyReadResult(policy, [])
            : new PolicyReadResult(null, validator.Errors);
    }

    /// <summary>Ends validation once the validator holds <see cref="MaxErrors"/> errors.</summary>
    private sealed class ErrorLimitReachedException : Exception;

    private static PolicyReadResult Fail(ErrorCode code, string pointer)
        => new(null, [new ValidationError(code, pointer)]);

    /// <summary>A value and its pointer.</summary>
    private readonly record struct Node(JsonValue Value, string Pointer);

    /// <summary>The members of an object, with the pointer of the object.</summary>
    private sealed class Members(JsonValue obj, string pointer)
    {
        internal IReadOnlyList<JsonMember> Items => obj.Members;

        internal string MemberPointer(string key) => JsonReader.ChildPointer(pointer, key);

        // A document with a repeated key never reaches validation, so a key names at most one member.
        internal Node? Get(string key)
        {
            foreach (JsonMember member in obj.Members)
            {
                if (string.Equals(member.Key, key, StringComparison.Ordinal))
                {
                    return new Node(member.Value, MemberPointer(key));
                }
            }

            return null;
        }

        internal bool Has(string key) => Get(key) is not null;

        internal bool IsEmpty => obj.Members.Count == 0;
    }

    private sealed class Validator
    {
        private static readonly string[] TopKeys = ["PolicyFormatVersion", "Metadata", "Enforcement", "TrustedSources", "Rules"];
        private static readonly string[] MetadataKeys = ["Id", "Publisher", "Revision", "PublishedAt", "ValidFrom", "ValidUntil", "Description", "SupportUrl"];
        private static readonly string[] SelectorKeys = ["Manager", "Source", "AnySource"];
        private static readonly string[] RuleKeys = ["Id", "Enabled", "Decision", "Reason", "Select", "Except", "Grants", "Forbids"];
        private static readonly string[] SelectionKeys = ["Operations", "Sources", "Packages", "Version", "Scopes", "Architectures", "Elevation"];
        private static readonly string[] VersionKeys = ["Minimum", "Maximum", "Prerelease"];
        private static readonly string[] PatternGrantKeys = ["Patterns", "Except"];

        private readonly List<ValidationError> _errors = [];

        internal IReadOnlyList<ValidationError> Errors => _errors;

        internal void Error(ErrorCode code, string pointer)
        {
            _errors.Add(new ValidationError(code, pointer));
            if (_errors.Count >= MaxErrors)
            {
                throw new ErrorLimitReachedException();
            }
        }

        /// <summary>Reports <c>UnknownKey</c> for each member not in <paramref name="known"/>.</summary>
        private void KnownKeys(Members obj, string[] known)
        {
            foreach (JsonMember member in obj.Items)
            {
                if (Array.IndexOf(known, member.Key) < 0)
                {
                    Error(ErrorCode.UnknownKey, obj.MemberPointer(member.Key));
                }
            }
        }

        private Node? Required(Members obj, string key)
        {
            Node? member = obj.Get(key);
            if (member is null)
            {
                Error(ErrorCode.MissingKey, obj.MemberPointer(key));
            }

            return member;
        }

        private Members? AsObject(Node node)
        {
            if (node.Value.Kind == JsonKind.Object)
            {
                return new Members(node.Value, node.Pointer);
            }

            Error(ErrorCode.WrongType, node.Pointer);
            return null;
        }

        private string? AsString(Node node)
        {
            if (node.Value.Kind == JsonKind.String)
            {
                return node.Value.Text;
            }

            Error(ErrorCode.WrongType, node.Pointer);
            return null;
        }

        private string? NonEmptyString(Node node)
        {
            string? text = AsString(node);
            if (text is null)
            {
                return null;
            }

            if (text.Length == 0)
            {
                Error(ErrorCode.InvalidValue, node.Pointer);
                return null;
            }

            return text;
        }

        private bool? AsBoolean(Node node)
        {
            if (node.Value.Kind == JsonKind.Boolean)
            {
                return node.Value.Boolean;
            }

            Error(ErrorCode.WrongType, node.Pointer);
            return null;
        }

        private Timestamp? ReadTimestamp(Node node)
        {
            string? text = AsString(node);
            if (text is null)
            {
                return null;
            }

            if (Evaluation.Timestamp.TryParse(text, out Timestamp timestamp))
            {
                return timestamp;
            }

            Error(ErrorCode.InvalidValue, node.Pointer);
            return null;
        }

        /// <summary>Reads a list, reporting <c>InvalidValue</c> when it is empty and <paramref name="nonEmpty"/> is set, and returns each element.</summary>
        /// <remarks>The pointer of an element is built when the element is reached, so a list of many invalid entries costs no more than the entries visited before the error limit.</remarks>
        private IEnumerable<Node> AsList(Node node, bool nonEmpty)
        {
            if (node.Value.Kind != JsonKind.Array)
            {
                Error(ErrorCode.WrongType, node.Pointer);
                return [];
            }

            if (nonEmpty && node.Value.Elements.Count == 0)
            {
                Error(ErrorCode.InvalidValue, node.Pointer);
                return [];
            }

            // UNTESTED: the list's own errors are reported above whether or not a caller enumerates the elements.
            // Every caller enumerates at once, so no test sees the difference, but a caller that checked something first or never enumerated would otherwise lose a WrongType or InvalidValue and accept an invalid document.
            // Keep these checks outside the iterator when changing this method.
            return Elements(node);

            static IEnumerable<Node> Elements(Node node)
            {
                for (int i = 0; i < node.Value.Elements.Count; i++)
                {
                    yield return new Node(
                        node.Value.Elements[i],
                        JsonReader.ChildPointer(node.Pointer, i.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                }
            }
        }

        /// <summary>Reads a non-empty list of values of a closed set.</summary>
        private List<T> ClosedList<T>(Node node)
            where T : struct, Enum
        {
            List<T> values = [];
            foreach (Node element in AsList(node, nonEmpty: true))
            {
                if (ClosedValue<T>(element) is { } value)
                {
                    values.Add(value);
                }
            }

            return values;
        }

        private T? ClosedValue<T>(Node node)
            where T : struct, Enum
        {
            string? name = AsString(node);
            if (name is null)
            {
                return null;
            }

            if (ClosedSet.TryParse(name, out T value))
            {
                return value;
            }

            Error(ErrorCode.InvalidValue, node.Pointer);
            return null;
        }

        /// <summary>Reads a non-empty list of patterns (§patterns).</summary>
        private List<string> Patterns(Node node)
        {
            List<string> patterns = [];
            foreach (Node element in AsList(node, nonEmpty: true))
            {
                if (NonEmptyString(element) is { } pattern)
                {
                    patterns.Add(pattern);
                }
            }

            return patterns;
        }

        internal Policy? ReadPolicy(Members top)
        {
            KnownKeys(top, TopKeys);

            PolicyMetadata? metadata = Required(top, "Metadata") is { } metadataNode ? ReadMetadata(metadataNode) : null;

            bool auditMode = top.Get("Enforcement") is { } enforcement && ReadEnforcement(enforcement);

            List<SourceSelector> trustedSources = [];
            if (Required(top, "TrustedSources") is { } trustedSourcesNode)
            {
                foreach (Node element in AsList(trustedSourcesNode, nonEmpty: false))
                {
                    if (ReadSourceSelector(element) is { } selector)
                    {
                        trustedSources.Add(selector);
                    }
                }
            }

            List<Rule> rules = [];
            if (Required(top, "Rules") is { } rulesNode)
            {
                HashSet<string> ids = new(StringComparer.Ordinal);
                foreach (Node element in AsList(rulesNode, nonEmpty: false))
                {
                    if (ReadRule(element, ids) is { } rule)
                    {
                        rules.Add(rule);
                    }
                }
            }

            return metadata is null ? null : new Policy(metadata, auditMode, trustedSources, rules);
        }

        /// <summary>Validates the metadata (§metadata).</summary>
        private PolicyMetadata? ReadMetadata(Node node)
        {
            if (AsObject(node) is not { } metadata)
            {
                return null;
            }

            KnownKeys(metadata, MetadataKeys);

            string? id = Required(metadata, "Id") is { } idNode ? NonEmptyString(idNode) : null;
            string? publisher = Required(metadata, "Publisher") is { } publisherNode ? NonEmptyString(publisherNode) : null;

            int? revision = null;
            if (Required(metadata, "Revision") is { } revisionNode)
            {
                if (revisionNode.Value.Kind != JsonKind.Number)
                {
                    Error(ErrorCode.WrongType, revisionNode.Pointer);
                }
                else if (ParseRevision(revisionNode.Value.Text) is { } parsed)
                {
                    revision = parsed;
                }
                else
                {
                    Error(ErrorCode.InvalidValue, revisionNode.Pointer);
                }
            }

            Timestamp? publishedAt = Required(metadata, "PublishedAt") is { } publishedAtNode ? ReadTimestamp(publishedAtNode) : null;

            Timestamp? validFrom = metadata.Get("ValidFrom") is { } validFromNode ? ReadTimestamp(validFromNode) : null;
            Timestamp? validUntil = null;
            if (metadata.Get("ValidUntil") is { } validUntilNode)
            {
                validUntil = ReadTimestamp(validUntilNode);
                if (validUntil is { } until && validFrom is { } from && until < from)
                {
                    Error(ErrorCode.InvalidValue, validUntilNode.Pointer);
                }
            }

            string? descriptionText = metadata.Get("Description") is { } description ? AsString(description) : null;
            string? supportUrlText = metadata.Get("SupportUrl") is { } supportUrl ? NonEmptyString(supportUrl) : null;

            return id is not null && publisher is not null && revision is { } r && publishedAt is { } published
                ? new PolicyMetadata(id, publisher, r, published, validFrom, validUntil, descriptionText, supportUrlText)
                : null;
        }

        /// <summary>Validates <c>Enforcement</c> and returns its audit mode (§audit-mode).</summary>
        private bool ReadEnforcement(Node node)
        {
            if (AsObject(node) is not { } enforcement)
            {
                return false;
            }

            KnownKeys(enforcement, ["AuditMode"]);

            return enforcement.Get("AuditMode") is { } auditMode && AsBoolean(auditMode) is true;
        }

        /// <summary>Reads a source selector (§source-selector).</summary>
        private SourceSelector? ReadSourceSelector(Node node)
        {
            if (AsObject(node) is not { } selector)
            {
                return null;
            }

            KnownKeys(selector, SelectorKeys);

            Manager? manager = Required(selector, "Manager") is { } managerNode ? ClosedValue<Manager>(managerNode) : null;

            string? source = selector.Get("Source") is { } sourceNode ? NonEmptyString(sourceNode) : null;

            if (selector.Get("AnySource") is { } anySource)
            {
                if (AsBoolean(anySource) is false)
                {
                    Error(ErrorCode.InvalidValue, anySource.Pointer);
                }

                if (selector.Has("Source"))
                {
                    Error(ErrorCode.ConflictingKeys, anySource.Pointer);
                }
            }
            else if (!selector.Has("Source"))
            {
                Error(ErrorCode.MissingKey, selector.MemberPointer("Source"));
            }

            return manager is { } m ? new SourceSelector(m, source) : null;
        }

        /// <summary>Reads a rule (§rules), recording its id in <paramref name="ids"/>.</summary>
        private Rule? ReadRule(Node node, HashSet<string> ids)
        {
            if (AsObject(node) is not { } rule)
            {
                return null;
            }

            KnownKeys(rule, RuleKeys);

            string? id = null;
            if (Required(rule, "Id") is { } idNode && AsString(idNode) is { } idText)
            {
                if (!IsRuleId(idText))
                {
                    Error(ErrorCode.InvalidValue, idNode.Pointer);
                }

                if (!ids.Add(idText))
                {
                    Error(ErrorCode.DuplicateRuleId, idNode.Pointer);
                }

                id = idText;
            }

            bool enabled = !(rule.Get("Enabled") is { } enabledNode && AsBoolean(enabledNode) is false);

            Outcome? decision = Required(rule, "Decision") is { } decisionNode ? ClosedValue<Outcome>(decisionNode) : null;

            string? reason = rule.Get("Reason") is { } reasonNode ? AsString(reasonNode) : null;

            Selection select = Required(rule, "Select") is { } selectNode ? ReadSelection(selectNode) ?? EmptySelection : EmptySelection;

            List<Selection> except = [];
            if (rule.Get("Except") is { } exceptNode)
            {
                foreach (Node element in AsList(exceptNode, nonEmpty: true))
                {
                    if (element.Value.Kind == JsonKind.Object && element.Value.Members.Count == 0)
                    {
                        Error(ErrorCode.InvalidValue, element.Pointer);
                    }
                    else if (ReadSelection(element) is { } selection)
                    {
                        except.Add(selection);
                    }
                }
            }

            List<OptInPatterns>? optIns = null;
            foreach ((string key, Outcome conflictingDecision) in (ReadOnlySpan<(string, Outcome)>)[("Grants", Outcome.Deny), ("Forbids", Outcome.Allow)])
            {
                if (rule.Get(key) is { } optInsNode)
                {
                    if (decision == conflictingDecision)
                    {
                        Error(ErrorCode.ConflictingKeys, optInsNode.Pointer);
                    }

                    optIns = ReadOptInPatterns(optInsNode);
                }
            }

            return id is not null && decision is { } d
                ? new Rule(id, enabled, d, reason, select, except, optIns)
                : null;
        }

        private static Selection EmptySelection { get; } = new(null, null, null, null, null, null, null);

        /// <summary>Reads a selection (§selection).</summary>
        private Selection? ReadSelection(Node node)
        {
            if (AsObject(node) is not { } obj)
            {
                return null;
            }

            KnownKeys(obj, SelectionKeys);

            List<Operation>? operations = obj.Get("Operations") is { } operationsNode ? ClosedList<Operation>(operationsNode) : null;

            // A named source and a version condition each require Operations without Uninstall, because an uninstall has no source or version a policy can check.
            // Each entry is the pointer at which a conflict with Uninstall is reported.
            List<string> withoutUninstall = [];

            List<SourceSelector>? sources = null;
            if (obj.Get("Sources") is { } sourcesNode)
            {
                if (sourcesNode.Value.Kind == JsonKind.Array
                    && sourcesNode.Value.Elements.Any(static entry => entry.Kind == JsonKind.Object && entry.Members.Any(static member => member.Key == "Source")))
                {
                    withoutUninstall.Add(sourcesNode.Pointer);
                }

                sources = [];
                foreach (Node element in AsList(sourcesNode, nonEmpty: true))
                {
                    if (ReadSourceSelector(element) is { } selector)
                    {
                        sources.Add(selector);
                    }
                }
            }

            List<string>? packages = obj.Get("Packages") is { } packagesNode ? Patterns(packagesNode) : null;

            VersionCondition? version = null;
            if (obj.Get("Version") is { } versionNode)
            {
                withoutUninstall.Add(versionNode.Pointer);
                version = ReadVersionCondition(versionNode);
            }

            if (withoutUninstall.Count > 0)
            {
                if (!obj.Has("Operations"))
                {
                    Error(ErrorCode.MissingKey, obj.MemberPointer("Operations"));
                }
                else if (operations is not null && operations.Contains(Operation.Uninstall))
                {
                    foreach (string pointer in withoutUninstall)
                    {
                        Error(ErrorCode.ConflictingKeys, pointer);
                    }
                }
            }

            List<Scope>? scopes = obj.Get("Scopes") is { } scopesNode ? ClosedList<Scope>(scopesNode) : null;
            List<Architecture>? architectures = obj.Get("Architectures") is { } architecturesNode ? ClosedList<Architecture>(architecturesNode) : null;
            Elevation? elevation = obj.Get("Elevation") is { } elevationNode ? ClosedValue<Elevation>(elevationNode) : null;

            return new Selection(operations, sources, packages, version, scopes, architectures, elevation);
        }

        /// <summary>Reads a version condition (§version-condition).</summary>
        private VersionCondition? ReadVersionCondition(Node node)
        {
            if (AsObject(node) is not { } obj)
            {
                return null;
            }

            KnownKeys(obj, VersionKeys);

            if (!(obj.Has("Minimum") || obj.Has("Maximum") || obj.Has("Prerelease")))
            {
                Error(ErrorCode.InvalidValue, node.Pointer);
            }

            PolicyVersion? minimum = ReadVersion(obj, "Minimum");
            PolicyVersion? maximum = ReadVersion(obj, "Maximum");

            if (minimum is not null && maximum is not null && maximum.CompareTo(minimum) < 0)
            {
                Error(ErrorCode.InvalidValue, obj.MemberPointer("Maximum"));
            }

            bool excludePrerelease = false;
            if (obj.Get("Prerelease") is { } prerelease)
            {
                if (AsString(prerelease) is { } text && !string.Equals(text, "Exclude", StringComparison.Ordinal))
                {
                    Error(ErrorCode.InvalidValue, prerelease.Pointer);
                }

                excludePrerelease = true;
            }

            return new VersionCondition(minimum, maximum, excludePrerelease);
        }

        private PolicyVersion? ReadVersion(Members obj, string key)
        {
            if (obj.Get(key) is not { } node || AsString(node) is not { } text)
            {
                return null;
            }

            if (PolicyVersion.TryParse(text, out PolicyVersion? version))
            {
                return version;
            }

            Error(ErrorCode.InvalidValue, node.Pointer);
            return null;
        }

        /// <summary>Reads a <c>Grants</c> or <c>Forbids</c> object (§grants).</summary>
        private List<OptInPatterns>? ReadOptInPatterns(Node node)
        {
            if (AsObject(node) is not { } obj)
            {
                return null;
            }

            if (obj.IsEmpty)
            {
                Error(ErrorCode.InvalidValue, node.Pointer);
                return null;
            }

            List<OptInPatterns> entries = [];
            foreach (JsonMember member in obj.Items)
            {
                string memberPointer = obj.MemberPointer(member.Key);
                if (!ClosedSet.TryParse(member.Key, out OptIn optIn))
                {
                    Error(ErrorCode.UnknownKey, memberPointer);
                    continue;
                }

                if (AsObject(new Node(member.Value, memberPointer)) is not { } grant)
                {
                    continue;
                }

                if (optIn is not (OptIn.CustomParameters or OptIn.CustomInstallLocation))
                {
                    KnownKeys(grant, []);
                    entries.Add(new OptInPatterns(optIn, [], []));
                    continue;
                }

                KnownKeys(grant, PatternGrantKeys);

                List<string> patterns = Required(grant, "Patterns") is { } patternsNode ? Patterns(patternsNode) : [];
                List<string> except = grant.Get("Except") is { } exceptNode ? Patterns(exceptNode) : [];

                if (optIn == OptIn.CustomInstallLocation)
                {
                    patterns = [.. patterns.Select(Text.NormalizeLocationPattern)];
                    except = [.. except.Select(Text.NormalizeLocationPattern)];
                }

                entries.Add(new OptInPatterns(optIn, patterns, except));
            }

            return entries;
        }
    }

    /// <summary>Returns the revision when <paramref name="spelling"/> is an integer from 1 to 2147483647 without a fraction or an exponent.</summary>
    private static int? ParseRevision(string spelling)
    {
        // The reader accepts no leading zero in the integer part of a number other than 0, so a longer spelling of digits is a larger number.
        if (spelling.Length is 0 or > 10 || !spelling.All(Ascii.IsDigit))
        {
            return null;
        }

        long revision = 0;
        foreach (char digit in spelling)
        {
            revision = (revision * 10) + (digit - '0');
        }

        return revision is >= 1 and <= int.MaxValue ? (int)revision : null;
    }

    /// <summary>Returns whether <paramref name="id"/> is an ASCII letter or digit followed by ASCII letters, digits, <c>.</c>, <c>_</c>, <c>:</c> and <c>-</c>.</summary>
    private static bool IsRuleId(string id)
    {
        if (id.Length == 0 || !Ascii.IsLetterOrDigit(id[0]))
        {
            return false;
        }

        foreach (char c in id.AsSpan(1))
        {
            if (!(Ascii.IsLetterOrDigit(c) || c is '.' or '_' or ':' or '-'))
            {
                return false;
            }
        }

        return true;
    }
}