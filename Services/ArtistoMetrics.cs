using System.Diagnostics.Metrics;

namespace ARTISTO.Services;

public sealed class ArtistoMetrics : IDisposable
{
    public const string MeterName = "ARTISTO.Orders";

    private readonly Meter _meter = new(MeterName);
    private readonly Counter<long> _ordersPlaced;
    private readonly Counter<long> _ordersCompleted;

    public ArtistoMetrics()
    {
        _ordersPlaced = _meter.CreateCounter<long>(
            "artisto.orders.placed", description: "Orders successfully created by direct purchases or accepted offers.");
        _ordersCompleted = _meter.CreateCounter<long>(
            "artisto.orders.completed", description: "Orders successfully completed by confirming receipt.");

        // Expose zero before the first order event.
        _ordersPlaced.Add(0);
        _ordersCompleted.Add(0);
    }

    public void RecordOrderPlaced() => _ordersPlaced.Add(1);

    public void RecordOrderCompleted() => _ordersCompleted.Add(1);

    public void Dispose() => _meter.Dispose();
}
