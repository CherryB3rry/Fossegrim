// TSLib - A free TeamSpeak 3 and 5 client library
// Copyright (C) 2017  TSLib contributors
//
// This program is free software: you can redistribute it and/or modify
// it under the terms of the Open Software License v. 3.0
//
// You should have received a copy of the Open Software License along with this
// program. If not, see <https://opensource.org/licenses/OSL-3.0>.

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System;
using System.Diagnostics.CodeAnalysis;
using System.Threading;

namespace TSLib;

/// <summary>
/// TSLib writes all its logs through <c>Microsoft.Extensions.Logging</c>.
/// Set <see cref="LoggerFactory"/> once at startup to receive them; until then TSLib logs nothing.
/// </summary>
public static class TsLogging
{
	private static ILoggerFactory loggerFactory = NullLoggerFactory.Instance;

	/// <summary>
	/// The factory TSLib creates its loggers from. Setting <see langword="null"/> turns TSLib's logging off.
	/// Loggers TSLib already holds use the new factory from their next write on,
	/// so the factory may be set after TSLib types were first used.
	/// </summary>
	[AllowNull]
	public static ILoggerFactory LoggerFactory
	{
		get => Volatile.Read(ref loggerFactory);
		set => Volatile.Write(ref loggerFactory, value ?? NullLoggerFactory.Instance);
	}

	internal static ILogger GetLogger(Type type) => GetLogger(type.FullName ?? type.Name);

	internal static ILogger GetLogger(string category) => new DeferredLogger(category);

	/// <summary>Resolves the real logger from the current <see cref="LoggerFactory"/> on use, so it can live in a static field.</summary>
	private sealed class DeferredLogger(string category) : ILogger
	{
		private sealed record Binding(ILoggerFactory Factory, ILogger Logger);

		private Binding? binding;

		private ILogger Current
		{
			get
			{
				var factory = LoggerFactory;
				var current = Volatile.Read(ref binding);
				if (current is null || !ReferenceEquals(current.Factory, factory))
				{
					current = new Binding(factory, Create(factory));
					Volatile.Write(ref binding, current);
				}
				return current.Logger;
			}
		}

		/// <summary>A factory that is replaced can be disposed of before every thread has seen the new one.</summary>
		private ILogger Create(ILoggerFactory factory)
		{
			try
			{
				return factory.CreateLogger(category);
			}
			catch (ObjectDisposedException)
			{
				return NullLogger.Instance;
			}
		}

		public IDisposable? BeginScope<TState>(TState state) where TState : notnull => Current.BeginScope(state);

		public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => Current.IsEnabled(logLevel);

		public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
			=> Current.Log(logLevel, eventId, state, exception, formatter);
	}
}

internal static class TsLoggerExtensions
{
	public static bool IsTraceEnabled(this ILogger logger) => logger.IsEnabled(Microsoft.Extensions.Logging.LogLevel.Trace);

	public static bool IsDebugEnabled(this ILogger logger) => logger.IsEnabled(Microsoft.Extensions.Logging.LogLevel.Debug);
}
