namespace PantryTracker.Core.Common;

public class PantryTrackerException(string message, Exception? innerException = null) : Exception(message, innerException);

public sealed class ConfigurationException(string message) : PantryTrackerException(message);

public sealed class InsufficientStockException(string message) : PantryTrackerException(message);

public sealed class NetworkUnavailableException(string message, Exception? innerException = null)
    : PantryTrackerException(message, innerException);
