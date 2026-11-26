// TSLib - A free TeamSpeak 3 and 5 client library
// Copyright (C) 2017  TSLib contributors
//
// This program is free software: you can redistribute it and/or modify
// it under the terms of the Open Software License v. 3.0
//
// You should have received a copy of the Open Software License along with this
// program. If not, see <https://opensource.org/licenses/OSL-3.0>.

using System;
using System.Collections.Frozen;
using System.Linq;
using System.Text;

namespace TSLib.Commands;

/// <summary>
/// What of a command or notification may be logged: its name, the names of its parameters and numeric IDs.
/// Other values are hidden, because they can be passwords, password hashes, tokens, keys or chat messages.
/// </summary>
internal static class CommandLogText
{
	public const string Hidden = "***";

	private const int MaxNameLength = 64;
	private const int MaxNumberLength = 20;

	private static readonly FrozenSet<string> NumericIds = new[]
	{
		"return_code", "id", "failed_permid", "clid", "cid", "cpid", "ctid", "cfid", "cldbid", "sid", "aclid", "pv",
		"targetmode", "target", "reasonid", "invokerid", "clientftfid", "serverftfid", "seekpos", "size", "port", "proto",
		"status",
	}.ToFrozenSet();

	/// <inheritdoc cref="CommandLogText"/>
	public static string Of(ReadOnlySpan<byte> command) => Of(Encoding.UTF8.GetString(command));

	/// <inheritdoc cref="CommandLogText"/>
	public static string Of(string command)
	{
		var entries = command.Split('|');
		var text = new StringBuilder();
		var parts = entries[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
		for (var i = 0; i < parts.Length; i++)
		{
			if (i > 0)
				text.Append(' ');
			text.Append(PartOf(parts[i], isFirst: i == 0));
		}
		if (entries.Length > 1)
			text.Append(" | ").Append(entries.Length - 1).Append(" more");
		return text.ToString();
	}

	/// <summary>The name, if it looks like the name of a command or parameter and could therefore not be a secret.</summary>
	public static string NameOf(string name) => IsName(name) ? name : Hidden;

	private static string PartOf(string part, bool isFirst)
	{
		var equals = part.IndexOf('=');
		if (equals < 0)
		{
			// Only the command and options stand alone. In a raw command, anything else could be a value.
			if (isFirst)
				return NameOf(part);
			return part.StartsWith('-') ? "-" + NameOf(part[1..]) : Hidden;
		}

		var key = part[..equals];
		var value = part[(equals + 1)..];
		var shownValue = value.Length == 0 ? "" : NumericIds.Contains(key) && IsNumber(value) ? value : Hidden;
		return $"{NameOf(key)}={shownValue}";
	}

	private static bool IsName(string text) =>
		text.Length is > 0 and <= MaxNameLength && text.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_');

	private static bool IsNumber(string text)
	{
		var digits = text.StartsWith('-') ? text[1..] : text;
		return digits.Length is > 0 and <= MaxNumberLength && digits.All(char.IsAsciiDigit);
	}
}
