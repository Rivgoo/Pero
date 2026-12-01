using System.Reflection;
using Pero.Core.Common.Errors;
using Pero.Core.Diagnostics;
using Pero.Core.Document;
using Pero.Core.Identity;
using Pero.Core.Morphology;
using Pero.Core.Pipeline;
using Pero.Core.Text;
using Pero.Engine.Data.Anagrams;
using Pero.Engine.Data.Fst;

namespace Pero.Tests.Architecture;

public sealed class DomainPurityAndEncapsulationTests
{
    private static readonly Type[] _immutableCoreValueAndAggregateTypes =
    [
        typeof(Diagnostic),
        typeof(SuggestedFix),
        typeof(TextEdit),
        typeof(RuleDescriptor),
        typeof(EngineWarning),
        typeof(TextSpan),
        typeof(OffsetAnchor),
        typeof(SourceText),
        typeof(Token),
        typeof(Sentence),
        typeof(Paragraph),
        typeof(AnalyzedDocument),
        typeof(LanguageCode),
        typeof(RuleId),
        typeof(Error),
        typeof(FieldError),
        typeof(ValidationError),
        typeof(TypoSignalProfile)
    ];

    [Fact]
    public void CoreTypes_MustHaveZeroJsonSerializationAttributes()
    {
        var offendingTypes = new List<string>();

        foreach (Type type in AssemblyCatalog.GetUserDefinedTypes(AssemblyCatalog.CoreAssembly))
        {
            if (HasJsonAttribute(type.GetCustomAttributesData()))
                offendingTypes.Add(type.FullName ?? type.Name);

            foreach (MemberInfo member in type.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                if (HasJsonAttribute(member.GetCustomAttributesData()))
                    offendingTypes.Add($"{type.Name}.{member.Name}");
            }
        }

        offendingTypes.Should().BeEmpty("Pero.Core must remain 100% persistence- and serialization-ignorant [INFRA-01]");
    }

    [Fact]
    public void CoreValueAndDiagnosticTypes_MustExposeZeroPublicPropertySetters()
    {
        var mutableProperties = new List<string>();

        foreach (Type type in _immutableCoreValueAndAggregateTypes)
        {
            foreach (PropertyInfo prop in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (prop.CanWrite && prop.SetMethod is { IsPublic: true })
                    mutableProperties.Add($"{type.Name}.{prop.Name}");
            }
        }

        mutableProperties.Should().BeEmpty("Core domain models and value objects must remain immutable");
    }

    [Fact]
    public void MorphologicalTagSubclasses_MustBeSealedAndImplementIEquatable()
    {
        Type baseTag = typeof(MorphologicalTag);
        var failing = new List<string>();

        foreach (Assembly assembly in AssemblyCatalog.AllSrcAssemblies)
        {
            foreach (Type type in AssemblyCatalog.GetUserDefinedTypes(assembly))
            {
                if (type == baseTag || !baseTag.IsAssignableFrom(type) || type.IsAbstract)
                    continue;

                if (!type.IsSealed)
                    failing.Add($"{type.FullName} (not sealed)");

                Type expectedEquatable = typeof(IEquatable<>).MakeGenericType(type);
                if (!expectedEquatable.IsAssignableFrom(type))
                    failing.Add($"{type.FullName} (missing IEquatable<{type.Name}>)");
            }
        }

        failing.Should().BeEmpty("All flyweight MorphologicalTag implementations must be sealed and value-equatable");
    }

    [Fact]
    public void BinaryIndexReaders_MustNotExposePublicByteArrayBuffers()
    {
        Type[] binaryTypes =
        [
            typeof(FstMorphologicalLexicon<>),
            typeof(FstMorphologicalLexicon),
            typeof(AnagramIndex)
        ];

        foreach (Type target in binaryTypes)
        {
            PropertyInfo[] byteProps = target.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static)
                .Where(static p => p.PropertyType == typeof(byte[]))
                .ToArray();

            FieldInfo[] byteFields = target.GetFields(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static)
                .Where(static f => f.FieldType == typeof(byte[]))
                .ToArray();

            byteProps.Should().BeEmpty($"{target.Name} must not leak raw binary byte arrays");
            byteFields.Should().BeEmpty($"{target.Name} must not leak raw binary byte fields");
        }
    }

    [Fact]
    public void AllUserDefinedSrcTypes_MustDeclareExplicitPeroNamespace()
    {
        var globalNamespaceTypes = new List<string>();

        foreach (Assembly assembly in AssemblyCatalog.AllSrcAssemblies)
        {
            foreach (Type type in AssemblyCatalog.GetUserDefinedTypes(assembly))
            {
                if (string.IsNullOrWhiteSpace(type.Namespace) ||
                    !type.Namespace.StartsWith("Pero.", StringComparison.Ordinal))
                {
                    globalNamespaceTypes.Add($"{assembly.GetName().Name}:{type.FullName}");
                }
            }
        }

        globalNamespaceTypes.Should().BeEmpty("Every user-defined type in src/ must reside inside an explicit Pero.* namespace");
    }

    private static bool HasJsonAttribute(IList<CustomAttributeData> attributes)
    {
        for (int i = 0; i < attributes.Count; i++)
        {
            string? ns = attributes[i].AttributeType.Namespace;
            if (ns is not null && ns.StartsWith("System.Text.Json.Serialization", StringComparison.Ordinal))
                return true;
        }

        return false;
    }
}
