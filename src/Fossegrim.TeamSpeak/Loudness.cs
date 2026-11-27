// TS3AudioBot - An advanced Musicbot for Teamspeak 3
// Copyright (C) 2017  TS3AudioBot contributors
//
// This program is free software: you can redistribute it and/or modify
// it under the terms of the Open Software License v. 3.0
//
// You should have received a copy of the Open Software License along with this
// program. If not, see <https://opensource.org/licenses/OSL-3.0>.

namespace Fossegrim.TeamSpeak;

/// <summary>
/// How loud a volume from 0 to 100 sounds. Ears hear loudness on a logarithmic scale, so the steps follow it over 40 dB:
/// see https://www.dr-lex.be/info-stuff/volumecontrols.html#table1.
/// </summary>
internal static class Loudness
{
	private const float MaxVolume = 100;
	private const float A = 1e-2f;
	private const float B = 4.61512f;

	/// <summary>The factor for the samples: 0 for silence, 1 for the volume of the source.</summary>
	public static float FactorOf(int volume) =>
		volume <= 0 ? 0 : volume >= MaxVolume ? 1 : Math.Clamp((float)(A * Math.Exp(B * (volume / MaxVolume))) - A, 0, 1);
}
