---
name: dotnet-logging
description: >
  High-performance C#/.NET logging with [LoggerMessage] source generators.
  Trigger when writing or reviewing C# code with logging, ILogger, or LogLevel.
---

# .NET High-Performance Logging

## Rules

1. **Always use `[LoggerMessage]` source-generated partial methods** — zero-alloc, compile-time verified.
2. **Fallback**: if source generation is impractical (one-off debug log, tiny utility), guard with `if (_logger.IsEnabled(LogLevel.Xxx))`.
3. **Never** use string interpolation (`$"..."`) in log messages.
4. **Always** use named placeholders (`{OrderId}`) for structured logging.
5. Apply silently — don't explain the pattern unless asked.

## File organization

Separate file `{ClassName}.Log.cs` with a partial class + nested `Log` class. IDE auto-nests it.

```csharp
// File: OrderService.Log.cs
public partial class OrderService
{
    private static partial class Log
    {
        [LoggerMessage(EventId = 1, Level = LogLevel.Information,
            Message = "Order {OrderId} placed for customer {CustomerId}")]
        public static partial void OrderPlaced(
            ILogger logger, string orderId, string customerId);

        [LoggerMessage(EventId = 2, Level = LogLevel.Error,
            Message = "Failed to process order {OrderId}")]
        public static partial void OrderProcessingFailed(
            ILogger logger, Exception exception, string orderId);
    }
}
```

```csharp
// File: OrderService.cs
public partial class OrderService
{
    private readonly ILogger<OrderService> _logger;

    public void PlaceOrder(string orderId, string customerId)
    {
        Log.OrderPlaced(_logger, orderId, customerId);
    }
}
```
