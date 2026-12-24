using System;

namespace System.Security.Cryptography
{
    /// <summary>
    /// Managed AES-CBC (FIPS-197). The browser build of .NET has no AES, and save files need it.
    /// </summary>
    public sealed class RijndaelManaged : SymmetricAlgorithm
    {
        public RijndaelManaged()
        {
            LegalBlockSizesValue = new[] { new KeySizes(128, 128, 0) };
            LegalKeySizesValue = new[] { new KeySizes(128, 256, 64) };
            BlockSizeValue = 128; KeySizeValue = 256; FeedbackSizeValue = 128;
            ModeValue = CipherMode.CBC; PaddingValue = PaddingMode.PKCS7;
        }
        public override void GenerateKey() => KeyValue = RandomNumberGenerator.GetBytes(KeySizeValue / 8);
        public override void GenerateIV() => IVValue = RandomNumberGenerator.GetBytes(16);
        public override ICryptoTransform CreateEncryptor(byte[] key, byte[] iv) => new AesTransform(key, iv, true, PaddingValue, ModeValue);
        public override ICryptoTransform CreateDecryptor(byte[] key, byte[] iv) => new AesTransform(key, iv, false, PaddingValue, ModeValue);
    }

    sealed class AesTransform : ICryptoTransform
    {
        static readonly byte[] S = new byte[256], Inv = new byte[256];
        static readonly byte[] M9 = new byte[256], M11 = new byte[256], M13 = new byte[256], M14 = new byte[256];

        static AesTransform()
        {
            byte p = 1, q = 1;
            do
            {
                p = (byte)(p ^ (p << 1) ^ ((p & 0x80) != 0 ? 0x1B : 0));
                q ^= (byte)(q << 1); q ^= (byte)(q << 2); q ^= (byte)(q << 4);
                if ((q & 0x80) != 0) q ^= 0x09;
                S[p] = (byte)(q ^ Rot(q, 1) ^ Rot(q, 2) ^ Rot(q, 3) ^ Rot(q, 4) ^ 0x63);
            } while (p != 1);
            S[0] = 0x63;
            for (int i = 0; i < 256; i++) Inv[S[i]] = (byte)i;
            for (int i = 0; i < 256; i++)
            {
                byte x2 = X((byte)i), x4 = X(x2), x8 = X(x4);
                M9[i] = (byte)(x8 ^ i); M11[i] = (byte)(x8 ^ x2 ^ i);
                M13[i] = (byte)(x8 ^ x4 ^ i); M14[i] = (byte)(x8 ^ x4 ^ x2);
            }
        }
        static byte Rot(byte v, int n) => (byte)((v << n) | (v >> (8 - n)));
        static byte X(byte v) => (byte)((v << 1) ^ ((v & 0x80) != 0 ? 0x1B : 0));

        readonly byte[] w, iv, chain = new byte[16], s = new byte[16], t = new byte[16];
        readonly int rounds;
        readonly bool encrypt, cbc;
        readonly PaddingMode padding;
        byte[] held; // last decrypted block, kept back until we know whether it holds padding

        public AesTransform(byte[] key, byte[] iv, bool encrypt, PaddingMode padding, CipherMode mode)
        {
            if (key.Length is not (16 or 24 or 32)) throw new CryptographicException("Invalid key size.");
            if (mode is not (CipherMode.CBC or CipherMode.ECB)) throw new CryptographicException("Unsupported mode.");
            if (padding is not (PaddingMode.PKCS7 or PaddingMode.None or PaddingMode.Zeros)) throw new CryptographicException("Unsupported padding.");
            cbc = mode == CipherMode.CBC;
            this.encrypt = encrypt; this.padding = padding;
            this.iv = cbc ? (byte[])iv.Clone() : new byte[16];
            if (this.iv.Length != 16) throw new CryptographicException("Invalid IV size.");
            this.iv.CopyTo(chain, 0);
            int nk = key.Length / 4;
            rounds = nk + 6;
            w = new byte[16 * (rounds + 1)];
            key.CopyTo(w, 0);
            byte rcon = 1;
            Span<byte> k = stackalloc byte[4];
            for (int i = nk; i < 4 * (rounds + 1); i++)
            {
                w.AsSpan(4 * i - 4, 4).CopyTo(k);
                if (i % nk == 0)
                {
                    byte f = k[0];
                    k[0] = (byte)(S[k[1]] ^ rcon); k[1] = S[k[2]]; k[2] = S[k[3]]; k[3] = S[f];
                    rcon = X(rcon);
                }
                else if (nk > 6 && i % nk == 4) for (int j = 0; j < 4; j++) k[j] = S[k[j]];
                for (int j = 0; j < 4; j++) w[4 * i + j] = (byte)(w[4 * (i - nk) + j] ^ k[j]);
            }
        }

        public int InputBlockSize => 16;
        public int OutputBlockSize => 16;
        public bool CanTransformMultipleBlocks => true;
        public bool CanReuseTransform => true;
        public void Dispose() { }

        void AddKey(int r) { for (int i = 0; i < 16; i++) s[i] ^= w[16 * r + i]; }

        void EncryptBlock(byte[] src, int so, byte[] dst, int d)
        {
            for (int i = 0; i < 16; i++) s[i] = (byte)(src[so + i] ^ (cbc ? chain[i] : 0));
            AddKey(0);
            for (int r = 1; r <= rounds; r++)
            {
                for (int c = 0; c < 4; c++) for (int j = 0; j < 4; j++) t[4 * c + j] = S[s[4 * ((c + j) & 3) + j]];
                if (r < rounds)
                    for (int c = 0; c < 16; c += 4)
                    {
                        byte a = t[c], b = t[c + 1], e = t[c + 2], f = t[c + 3], all = (byte)(a ^ b ^ e ^ f);
                        s[c] = (byte)(a ^ all ^ X((byte)(a ^ b))); s[c + 1] = (byte)(b ^ all ^ X((byte)(b ^ e)));
                        s[c + 2] = (byte)(e ^ all ^ X((byte)(e ^ f))); s[c + 3] = (byte)(f ^ all ^ X((byte)(f ^ a)));
                    }
                else t.CopyTo(s, 0);
                AddKey(r);
            }
            s.CopyTo(dst, d);
            if (cbc) s.CopyTo(chain, 0);
        }

        void DecryptBlock(byte[] src, int so, byte[] dst, int d)
        {
            Span<byte> cipher = stackalloc byte[16];
            src.AsSpan(so, 16).CopyTo(cipher);
            cipher.CopyTo(s);
            AddKey(rounds);
            for (int r = rounds - 1; r >= 0; r--)
            {
                for (int c = 0; c < 4; c++) for (int j = 0; j < 4; j++) t[4 * ((c + j) & 3) + j] = Inv[s[4 * c + j]];
                t.CopyTo(s, 0);
                AddKey(r);
                if (r > 0)
                    for (int c = 0; c < 16; c += 4)
                    {
                        byte a = s[c], b = s[c + 1], e = s[c + 2], f = s[c + 3];
                        s[c] = (byte)(M14[a] ^ M11[b] ^ M13[e] ^ M9[f]); s[c + 1] = (byte)(M9[a] ^ M14[b] ^ M11[e] ^ M13[f]);
                        s[c + 2] = (byte)(M13[a] ^ M9[b] ^ M14[e] ^ M11[f]); s[c + 3] = (byte)(M11[a] ^ M13[b] ^ M9[e] ^ M14[f]);
                    }
            }
            for (int i = 0; i < 16; i++) dst[d + i] = (byte)(s[i] ^ (cbc ? chain[i] : 0));
            if (cbc) cipher.CopyTo(chain);
        }

        public int TransformBlock(byte[] input, int io, int count, byte[] output, int oo)
        {
            int start = oo;
            for (int end = io + count; io < end; io += 16)
            {
                if (encrypt) { EncryptBlock(input, io, output, oo); oo += 16; continue; }
                if (padding != PaddingMode.PKCS7) { DecryptBlock(input, io, output, oo); oo += 16; continue; }
                var block = new byte[16];
                DecryptBlock(input, io, block, 0);
                if (held != null) { held.CopyTo(output, oo); oo += 16; }
                held = block;
            }
            return oo - start;
        }

        public byte[] TransformFinalBlock(byte[] input, int io, int count)
        {
            byte[] result;
            if (encrypt)
            {
                int pad = padding == PaddingMode.PKCS7 ? 16 - count % 16 : padding == PaddingMode.Zeros ? (16 - count % 16) % 16 : 0;
                var buf = new byte[count + pad];
                Array.Copy(input, io, buf, 0, count);
                if (buf.Length % 16 != 0) throw new CryptographicException("Input is not a whole number of blocks.");
                if (padding == PaddingMode.PKCS7) buf.AsSpan(count).Fill((byte)pad);
                for (int i = 0; i < buf.Length; i += 16) EncryptBlock(buf, i, buf, i);
                result = buf;
            }
            else
            {
                if (count % 16 != 0) throw new CryptographicException("Input is not a whole number of blocks.");
                int lead = held == null ? 0 : 16;
                var buf = new byte[lead + count];
                held?.CopyTo(buf, 0);
                for (int i = 0; i < count; i += 16) DecryptBlock(input, io + i, buf, lead + i);
                if (padding == PaddingMode.PKCS7 && buf.Length > 0)
                {
                    int pad = buf[^1];
                    if (pad is < 1 or > 16) throw new CryptographicException("Padding is invalid.");
                    for (int i = buf.Length - pad; i < buf.Length; i++) if (buf[i] != pad) throw new CryptographicException("Padding is invalid.");
                    Array.Resize(ref buf, buf.Length - pad);
                }
                result = buf;
            }
            held = null;
            iv.CopyTo(chain, 0);
            return result;
        }
    }
}
