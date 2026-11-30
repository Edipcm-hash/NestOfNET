using System;
using System.Numerics;
using System.Security.Cryptography;

namespace NestOfNET.Engine
{
    /// <summary>
    /// X25519 (RFC 7748) enough for Cloudflare WARP registration. BigInteger is not
    /// constant-time, but the key is generated, used for one registration and stored
    /// with SYSTEM-only ACL: the threat model matches the original engines.
    /// </summary>
    internal static class X25519
    {
        private static readonly BigInteger P = BigInteger.Pow(2, 255) - 19;
        private static readonly BigInteger A24 = new BigInteger(121665);

        public static byte[] RandomBytes(int count)
        {
            byte[] buffer = new byte[count];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(buffer);
            return buffer;
        }

        public static string RandomHex(int bytes)
        {
            byte[] buffer = RandomBytes(bytes);
            var builder = new System.Text.StringBuilder(bytes * 2);
            foreach (byte b in buffer) builder.Append(b.ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
            return builder.ToString();
        }

        private static BigInteger ToBig(byte[] bytes)
        {
            byte[] copy = new byte[bytes.Length + 1];
            Array.Copy(bytes, copy, bytes.Length);
            return new BigInteger(copy);
        }

        private static byte[] To32(BigInteger value)
        {
            byte[] raw = value.ToByteArray();
            byte[] result = new byte[32];
            Array.Copy(raw, result, Math.Min(32, raw.Length));
            return result;
        }

        private static void CSwap(BigInteger swap, ref BigInteger a, ref BigInteger b)
        {
            BigInteger delta = swap * ((a - b) % P);
            a = (a - delta) % P;
            b = (b + delta) % P;
        }

        public static byte[] ScalarMult(byte[] scalar, byte[] point)
        {
            byte[] k = new byte[32];
            Array.Copy(scalar, k, 32);
            k[0] &= 248;
            k[31] &= 127;
            k[31] |= 64;

            byte[] u = new byte[32];
            Array.Copy(point, u, 32);
            u[31] &= 127;

            BigInteger kInt = new BigInteger(k);
            BigInteger x1 = ToBig(u);
            BigInteger x2 = BigInteger.One, z2 = BigInteger.Zero, x3 = x1, z3 = BigInteger.One;
            BigInteger swap = BigInteger.Zero;

            for (int t = 254; t >= 0; t--)
            {
                BigInteger kt = (kInt >> t) & BigInteger.One;
                swap ^= kt;
                CSwap(swap, ref x2, ref x3);
                CSwap(swap, ref z2, ref z3);
                swap = kt;

                BigInteger a = (x2 + z2) % P;
                BigInteger aa = (a * a) % P;
                BigInteger b = (x2 - z2) % P;
                BigInteger bb = (b * b) % P;
                BigInteger e = (aa - bb) % P;
                BigInteger c = (x3 + z3) % P;
                BigInteger d = (x3 - z3) % P;
                BigInteger da = (d * a) % P;
                BigInteger cb = (c * b) % P;
                BigInteger sum = (da + cb) % P;
                BigInteger diff = (da - cb) % P;

                x3 = (sum * sum) % P;
                z3 = (x1 * ((diff * diff) % P)) % P;
                x2 = (aa * bb) % P;
                z2 = (e * ((aa + (A24 * e) % P) % P)) % P;
            }

            CSwap(swap, ref x2, ref x3);
            CSwap(swap, ref z2, ref z3);
            BigInteger inverse = BigInteger.ModPow(z2, P - 2, P);
            return To32((x2 * inverse) % P);
        }

        public static byte[] PublicKey(byte[] privateKey)
        {
            byte[] basePoint = new byte[32];
            basePoint[0] = 9;
            return ScalarMult(privateKey, basePoint);
        }

        public static string Base64(byte[] bytes) { return Convert.ToBase64String(bytes); }
        public static byte[] FromBase64(string value) { return Convert.FromBase64String(value); }
    }
}
