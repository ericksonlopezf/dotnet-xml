// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.Logging;

namespace EricksonLopez.Xml.Validation.Tests.Common;

public sealed class TestLogger<T> : ILogger<T>
{
    public readonly record struct LogEntry(
        LogLevel LogLevel,
        EventId EventId,
        string Message,
        IReadOnlyList<KeyValuePair<string, object?>>? StructuredState);

    private readonly object _lock = new();
    private readonly List<string> _loggedMessages = [];
    private readonly List<LogEntry> _loggedEntries = [];
    private readonly LogLevel _minimumLevel;

    public TestLogger(LogLevel minimumLevel = LogLevel.Trace)
    {
        _minimumLevel = minimumLevel;
    }

    public IReadOnlyList<string> LoggedMessages
    {
        get
        {
            lock (_lock)
            {
                return [.. _loggedMessages];
            }
        }
    }

    public IReadOnlyList<LogEntry> LoggedEntries
    {
        get
        {
            lock (_lock)
            {
                return [.. _loggedEntries];
            }
        }
    }

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => logLevel >= _minimumLevel;

    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        if (!IsEnabled(logLevel))
        {
            return;
        }

        var message = formatter(state, exception);
        var pairs = state is IEnumerable<KeyValuePair<string, object?>> kvps
            ? kvps.ToArray()
            : null;

        lock (_lock)
        {
            _loggedMessages.Add(message);
            _loggedEntries.Add(new LogEntry(logLevel, eventId, message, pairs));
        }
    }
}
