// TSLib - A free TeamSpeak 3 and 5 client library
// Copyright (C) 2017  TSLib contributors
//
// This program is free software: you can redistribute it and/or modify
// it under the terms of the Open Software License v. 3.0
//
// You should have received a copy of the Open Software License along with this
// program. If not, see <https://opensource.org/licenses/OSL-3.0>.

using Org.BouncyCastle.Math.EC.Rfc7748;
using System;

namespace TSLib.Full;

/// <summary>
/// A point on edwards25519. TeamSpeak's license chain and key exchange need raw point arithmetic on
/// Ed25519 encoded keys, which signing APIs don't offer. The field arithmetic comes from BouncyCastle;
/// this type adds the point formulas of RFC 8032, 5.1.
/// </summary>
internal sealed class Edwards25519Point
{
	public const int EncodedLength = 32;
	public const int ScalarLength = 32;

	/// <summary>The curve constant d = -121665/121666.</summary>
	private static readonly int[] D = DecodeField(
	[
		0xa3, 0x78, 0x59, 0x13, 0xca, 0x4d, 0xeb, 0x75, 0xab, 0xd8, 0x41, 0x41, 0x4d, 0x0a, 0x70, 0x00,
		0x98, 0xe8, 0x79, 0x77, 0x79, 0x40, 0xc7, 0x8c, 0x73, 0xfe, 0x6f, 0x2b, 0xee, 0x6c, 0x03, 0x52
	]);
	private static readonly int[] D2 = AddCarry(D, D);

	private static readonly Edwards25519Point BasePoint = Decode(
	[
		0x58, 0x66, 0x66, 0x66, 0x66, 0x66, 0x66, 0x66, 0x66, 0x66, 0x66, 0x66, 0x66, 0x66, 0x66, 0x66,
		0x66, 0x66, 0x66, 0x66, 0x66, 0x66, 0x66, 0x66, 0x66, 0x66, 0x66, 0x66, 0x66, 0x66, 0x66, 0x66
	]) ?? throw new InvalidOperationException("The base point must be valid");

	// Extended coordinates: affine x = X / Z, y = Y / Z, and T = X * Y / Z.
	// All four are kept carried, so that one addition fits between two multiplications.
	private readonly int[] x;
	private readonly int[] y;
	private readonly int[] z;
	private readonly int[] t;

	private Edwards25519Point(int[] x, int[] y, int[] z, int[] t)
	{
		this.x = x;
		this.y = y;
		this.z = z;
		this.t = t;
	}

	/// <summary>Reads a point from its Ed25519 encoding.</summary>
	/// <returns>The point or null when the encoding is not a point on the curve.</returns>
	public static Edwards25519Point? Decode(ReadOnlySpan<byte> encoded)
	{
		if (encoded.Length != EncodedLength)
			return null;

		var y = DecodeField(encoded);

		// x^2 = (y^2 - 1) / (d * y^2 + 1)
		var numerator = X25519Field.Create();
		X25519Field.Sqr(y, numerator);
		var denominator = Mul(D, numerator);
		X25519Field.SubOne(numerator);
		X25519Field.AddOne(denominator);
		var x = X25519Field.Create();
		if (!X25519Field.SqrtRatioVar(numerator, denominator, x))
			return null;

		X25519Field.Normalize(x);
		bool signBit = (encoded[^1] & 0x80) != 0;
		if (IsOdd(x) != signBit)
		{
			X25519Field.Negate(x, x);
			X25519Field.Carry(x);
		}

		return new Edwards25519Point(x, y, One(), Mul(x, y));
	}

	public static Edwards25519Point MultiplyBase(ReadOnlySpan<byte> scalar) => BasePoint.Multiply(scalar);

	/// <summary>Multiplies this point with a little endian scalar, in time independent of the scalar's value.</summary>
	/// <remarks>The scalar is not reduced by the group order, since the point may have a small-order component.</remarks>
	public Edwards25519Point Multiply(ReadOnlySpan<byte> scalar)
	{
		if (scalar.Length != ScalarLength)
			throw new ArgumentException($"A scalar must have {ScalarLength} bytes", nameof(scalar));

		var result = new Edwards25519Point(X25519Field.Create(), One(), One(), X25519Field.Create());
		for (int i = ScalarLength * 8 - 1; i >= 0; i--)
		{
			result = result.Add(result);
			var sum = result.Add(this);
			int bit = (scalar[i / 8] >> (i % 8)) & 1;
			result.ConditionalAssign(-bit, sum);
		}
		return result;
	}

	/// <summary>Adds two points. The formula is complete: it has no exceptions for equal or neutral points.</summary>
	public Edwards25519Point Add(Edwards25519Point other)
	{
		// RFC 8032, 5.1.4
		var a = Mul(Sub(y, x), Sub(other.y, other.x));
		var b = Mul(Add(y, x), Add(other.y, other.x));
		var c = Mul(Mul(t, D2), other.t);
		var zz = Mul(z, other.z);
		var d = AddCarry(zz, zz);
		var e = Sub(b, a);
		var f = Sub(d, c);
		var g = Add(d, c);
		var h = Add(b, a);
		return new Edwards25519Point(Mul(e, f), Mul(g, h), Mul(f, g), Mul(e, h));
	}

	/// <summary>Writes the point in its Ed25519 encoding.</summary>
	public byte[] Encode()
	{
		var zInverse = X25519Field.Create();
		X25519Field.Inv(z, zInverse);
		var affineX = Mul(x, zInverse);
		var affineY = Mul(y, zInverse);
		X25519Field.Normalize(affineX);
		X25519Field.Normalize(affineY);

		var encoded = new byte[EncodedLength];
		X25519Field.Encode(affineY, encoded);
		if (IsOdd(affineX))
			encoded[^1] |= 0x80;
		return encoded;
	}

	/// <summary>Brings a scalar into the form Ed25519 and X25519 use for private keys.</summary>
	public static void ClampScalar(Span<byte> scalar)
	{
		scalar[0] &= 0xF8;
		scalar[31] &= 0x7F;
		scalar[31] |= 0x40;
	}

	/// <param name="mask">-1 to take the value of <paramref name="source"/>, 0 to keep the current one.</param>
	/// <param name="source">The point to copy from.</param>
	private void ConditionalAssign(int mask, Edwards25519Point source)
	{
		X25519Field.CMov(mask, source.x, 0, x, 0);
		X25519Field.CMov(mask, source.y, 0, y, 0);
		X25519Field.CMov(mask, source.z, 0, z, 0);
		X25519Field.CMov(mask, source.t, 0, t, 0);
	}

	private static int[] DecodeField(ReadOnlySpan<byte> encoded)
	{
		var result = X25519Field.Create();
		X25519Field.Decode255(encoded, result);
		return result;
	}

	private static int[] One()
	{
		var result = X25519Field.Create();
		X25519Field.One(result);
		return result;
	}

	private static int[] Mul(int[] a, int[] b)
	{
		var result = X25519Field.Create();
		X25519Field.Mul(a, b, result);
		return result;
	}

	private static int[] Add(int[] a, int[] b)
	{
		var result = X25519Field.Create();
		X25519Field.Add(a, b, result);
		return result;
	}

	private static int[] AddCarry(int[] a, int[] b)
	{
		var result = Add(a, b);
		X25519Field.Carry(result);
		return result;
	}

	private static int[] Sub(int[] a, int[] b)
	{
		var result = X25519Field.Create();
		X25519Field.Sub(a, b, result);
		return result;
	}

	private static bool IsOdd(int[] normalized) => (normalized[0] & 1) != 0;
}
