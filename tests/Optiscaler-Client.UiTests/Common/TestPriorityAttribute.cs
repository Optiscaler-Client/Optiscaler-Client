using System;
using Xunit;
using Xunit.Abstractions;
using Xunit.Sdk;
using System.Collections.Generic;
using System.Linq;

namespace OptiscalerClient.Tests.Common;

/// <summary>
/// Marks a test with a numeric priority. Lower number = runs first.
/// Requires [TestCaseOrderer] on the test class.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class TestPriorityAttribute(int priority) : Attribute
{
    public int Priority { get; } = priority;
}

/// <summary>
/// xUnit orderer that sorts tests by [TestPriority] ascending.
/// Tests without the attribute default to priority 0.
/// </summary>
public sealed class PriorityOrderer : ITestCaseOrderer
{
    public IEnumerable<TTestCase> OrderTestCases<TTestCase>(IEnumerable<TTestCase> testCases)
        where TTestCase : ITestCase
    {
        return testCases.OrderBy(tc =>
            tc.TestMethod.Method
              .GetCustomAttributes(typeof(TestPriorityAttribute).AssemblyQualifiedName!)
              .OfType<IAttributeInfo>()
              .Select(a => a.GetNamedArgument<int>("Priority"))
              .DefaultIfEmpty(0)
              .First());
    }
}
