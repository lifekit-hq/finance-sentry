namespace FinanceSentry.Tests.Integration.Shared;

using System.Reflection;
using FluentAssertions;
using Xunit;

/// <summary>
/// Every test that needs a Postgres container is a <see cref="DockerRequiredFactAttribute"/>, so a run without a
/// Docker socket (the 2 GB SDK container of <c>scripts/test-backend.sh</c> and the local gate) skips it instead of
/// failing with Testcontainers' <c>DockerUnavailableException</c>. CI has Docker, where a plain <c>[Fact]</c>
/// passes, so this check is what catches the slip there.
/// <para>
/// A test class needs a container when a field of it, or of a base class or nested type in this assembly, holds a
/// <see cref="TestDatabase"/> or a Testcontainers type, directly or as a generic argument. Nested types count
/// because the compiler moves an async method's locals and awaiters into fields of its state machine: an
/// <c>await using var database = await PostgresServer.Postgres14.CreateDatabaseAsync()</c> inside a test or a
/// helper is seen as well as a <c>_database</c> field reserved in <c>InitializeAsync</c>.
/// </para>
/// </summary>
public sealed class DockerRequiredFactCoverageTests
{
    private const BindingFlags AllDeclaredFields =
        BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic
        | BindingFlags.DeclaredOnly;

    [Fact]
    public void EveryTestThatNeedsAPostgresContainer_IsADockerRequiredFact()
    {
        var containerClasses = typeof(DockerRequiredFactCoverageTests).Assembly.GetTypes()
            .Where(NeedsAContainer)
            .ToList();

        var plainFacts = containerClasses
            .SelectMany(type => type.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public))
            .Where(method => method.IsDefined(typeof(FactAttribute), inherit: true)
                && !method.IsDefined(typeof(DockerRequiredFactAttribute), inherit: true))
            .Select(method => $"{method.ReflectedType!.FullName}.{method.Name}");

        containerClasses.Should().Contain(
            typeof(SharedPostgresIsolationTests), "the scan has to recognise a class that reserves a database");
        plainFacts.Should().BeEmpty(
            "a test that needs a Postgres container must be [DockerRequiredFact], or a run without Docker fails it");
    }

    private static bool NeedsAContainer(Type type) => HoldsAContainer(type, []);

    // The walk stays in this assembly and visits each type once: a nested type may derive from the type it sits
    // in, which sent an unguarded walk round that loop until the stack overflowed.
    private static bool HoldsAContainer(Type type, HashSet<Type> seen) =>
        type.Assembly == typeof(DockerRequiredFactCoverageTests).Assembly
        && seen.Add(type)
        && (type.GetFields(AllDeclaredFields).Any(field => IsContainerType(field.FieldType))
            || (type.BaseType is { } baseType && HoldsAContainer(baseType, seen))
            || type.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic)
                .Any(nested => HoldsAContainer(nested, seen)));

    private static bool IsContainerType(Type type) =>
        type == typeof(TestDatabase)
        || type.Assembly.GetName().Name!.StartsWith("Testcontainers", StringComparison.Ordinal)
        || (type.HasElementType && IsContainerType(type.GetElementType()!))
        || (type.IsGenericType && type.GetGenericArguments().Any(IsContainerType));
}
