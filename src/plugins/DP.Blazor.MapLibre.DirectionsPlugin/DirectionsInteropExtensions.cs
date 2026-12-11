namespace DP.Blazor.MapLibre.DirectionsPlugin;

/// <summary>
/// The single place that maps C# enum members to the event names used by maplibre-gl-directions.
/// </summary>
internal static class DirectionsInteropExtensions
{
    public static string ToEventName(this DirectionsEventType eventType) =>
        eventType switch
        {
            DirectionsEventType.AddWaypoint => "addwaypoint",
            DirectionsEventType.BeforeAddWaypoint => "beforeaddwaypoint",
            DirectionsEventType.RemoveWaypoint => "removewaypoint",
            DirectionsEventType.BeforeRemoveWaypoint => "beforeremovewaypoint",
            DirectionsEventType.MoveWaypoint => "movewaypoint",
            DirectionsEventType.BeforeMoveWaypoint => "beforemovewaypoint",
            DirectionsEventType.BeforeCreateHoverpoint => "beforecreatehoverpoint",
            DirectionsEventType.SetWaypoints => "setwaypoints",
            DirectionsEventType.RotateWaypoints => "rotatewaypoints",
            DirectionsEventType.FetchRoutesStart => "fetchroutesstart",
            DirectionsEventType.FetchRoutesEnd => "fetchroutesend",
            _ => throw new ArgumentOutOfRangeException(nameof(eventType), eventType, null),
        };
}
