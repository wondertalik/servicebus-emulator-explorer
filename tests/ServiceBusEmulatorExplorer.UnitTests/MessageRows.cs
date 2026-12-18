using System.Globalization;
using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components;

namespace ServiceBusEmulatorExplorer.UnitTests;

/// <summary>
/// Finds message rows in a rendered grid by their sequence number.
/// </summary>
public static class MessageRows
{
    public static IElement Row<TComponent>(this IRenderedComponent<TComponent> component, long sequenceNumber)
        where TComponent : IComponent
    {
        string text = sequenceNumber.ToString(CultureInfo.InvariantCulture);
        return component.FindAll("span.sequence-number")
            .First(number => number.TextContent.Trim() == text)
            .Closest("tr")!;
    }

    public static string[] SequenceNumbers<TComponent>(this IRenderedComponent<TComponent> component)
        where TComponent : IComponent
    {
        return component.FindAll("span.sequence-number").Select(number => number.TextContent.Trim()).ToArray();
    }
}
