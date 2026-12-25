using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;

namespace Karubun.IO
{
    /// <summary>パスワードで暗号化した docx（MS-OFFCRYPTO の Agile 方式、AES-256 / SHA-512）。</summary>
    public static class Locked
    {
        /// <summary>パスワードを尋ねる。引数は「前回の入力が違っていたか」。null を返すと取り消し。</summary>
        public static Func<bool, string> Ask;
        /// <summary>最後に開いた文書のパスワード。暗号化されていなければ null。</summary>
        public static string Last;
        private const int Spin = 100000, Seg = 4096;
        private static readonly byte[] KIn = Hex("fea7d2763b4b9e79"), KHash = Hex("d7aa0f6d3061344e"), KVal = Hex("146e0be7abacd0d6"), KMac = Hex("5fb2ad010cb9e1f6"), KMacV = Hex("a0677f02b22c8433");
        private static readonly XNamespace E = "http://schemas.microsoft.com/office/2006/encryption", P = "http://schemas.microsoft.com/office/2006/keyEncryptor/password";

        public static MemoryStream Open(string path)
        {
            byte[] info, pkg;
            try
            {
                Check(StgOpenStorage(path, null, 0x20, IntPtr.Zero, 0, out var st));
                try { info = Get(st, "EncryptionInfo"); pkg = Get(st, "EncryptedPackage"); } finally { Marshal.ReleaseComObject(st); }
            }
            catch (COMException e) { throw new InvalidDataException(L.T("this_is_an_old_doc_file"), e); }
            if (info.Length < 8 || pkg.Length < 8) throw new InvalidDataException(L.T("the_encrypted_document_is_corrupted"));
            if (BitConverter.ToUInt16(info, 0) != 4 || BitConverter.ToUInt16(info, 2) != 4) throw new InvalidDataException(L.T("this_encryption_method_is_not_supported"));
            XElement x; using (var r = System.Xml.XmlReader.Create(new MemoryStream(info, 8, info.Length - 8), new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Prohibit, XmlResolver = null })) x = XElement.Load(r);
            var kd = x.Element(E + "keyData"); var ek = x.Descendants(P + "encryptedKey").FirstOrDefault(); if (kd == null || ek == null) throw new InvalidDataException(L.T("this_encryption_method_is_not_supported_2"));
            foreach (var n in new[] { kd, ek }) if ((string)n.Attribute("cipherAlgorithm") != "AES" || (string)n.Attribute("cipherChaining") != "ChainingModeCBC" || (int)n.Attribute("blockSize") != 16) throw new InvalidDataException(L.T("this_encryption_method_is_not_supported_2"));
            string ha = (string)ek.Attribute("hashAlgorithm"), hk = (string)kd.Attribute("hashAlgorithm"); byte[] salt = B(ek, "saltValue"), ks = B(kd, "saltValue"); int bits = (int)ek.Attribute("keyBits"), spin = (int)ek.Attribute("spinCount"); if (spin < 0 || spin > 10000000) throw new InvalidDataException(L.T("the_encryption_information_is_corrupted"));
            if (bits is not (128 or 192 or 256)) throw new InvalidDataException(L.T("this_encryption_method_is_not_supported_2"));
            using var h = Hash(ha); using var h2 = Hash(hk); bool bad = false;
            for (; ; )
            {
                string pw = Ask?.Invoke(bad); if (pw == null) throw new InvalidDataException(L.T("the_document_was_not_opened_because"));
                var b = Base(h, salt, pw, spin); byte[] dec(byte[] k, string a) => Aes(Key(h, b, k, bits), salt, B(ek, a), false);
                var v = h.ComputeHash(dec(KIn, "encryptedVerifierHashInput").Take((int)ek.Attribute("saltSize")).ToArray()); if (!Same(v, dec(KHash, "encryptedVerifierHashValue"))) { bad = true; continue; }
                var key = dec(KVal, "encryptedKeyValue").Take((int)kd.Attribute("keyBits") / 8).ToArray();
                if (x.Element(E + "dataIntegrity") is { } di) { var mk = Aes(key, Iv(h2, ks, KMac), B(di, "encryptedHmacKey"), false); using var m = Mac(hk); m.Key = mk.Take(h2.HashSize / 8).ToArray(); if (!Same(m.ComputeHash(pkg), Aes(key, Iv(h2, ks, KMacV), B(di, "encryptedHmacValue"), false))) throw new InvalidDataException(L.T("the_encrypted_document_is_corrupted_or")); }
                long size = BitConverter.ToInt64(pkg, 0); if (size < 0 || size > pkg.Length - 8) throw new InvalidDataException(L.T("the_encrypted_document_is_corrupted"));
                Last = pw; return new MemoryStream(Body(h2, key, ks, pkg, 8, pkg.Length - 8, false), 0, (int)size);
            }
        }

        public static void Save(string path, byte[] zip, string pw)
        {
            using var h = SHA512.Create(); byte[] salt = Rnd(16), ks = Rnd(16), key = Rnd(32), ver = Rnd(16), mk = Rnd(64); var b = Base(h, salt, pw, Spin); string enc(byte[] k, byte[] d) => Convert.ToBase64String(Aes(Key(h, b, k, 256), salt, d, true));
            var pad = new byte[(zip.Length + 15) / 16 * 16]; Buffer.BlockCopy(zip, 0, pad, 0, zip.Length); var pkg = BitConverter.GetBytes((long)zip.Length).Concat(Body(h, key, ks, pad, 0, pad.Length, true)).ToArray(); byte[] mac; using (var m = new HMACSHA512(mk)) mac = m.ComputeHash(pkg);
            // Word は属性の並びや名前空間の宣言まで決まった形でないと「壊れている」とみなすので、Word と同じ文字列で書く
            string common(byte[] s) => $"saltSize=\"16\" blockSize=\"16\" keyBits=\"256\" hashSize=\"64\" cipherAlgorithm=\"AES\" cipherChaining=\"ChainingModeCBC\" hashAlgorithm=\"SHA512\" saltValue=\"{Convert.ToBase64String(s)}\"";
            string xml = $"<encryption xmlns=\"{E.NamespaceName}\" xmlns:p=\"{P.NamespaceName}\" xmlns:c=\"http://schemas.microsoft.com/office/2006/keyEncryptor/certificate\"><keyData {common(ks)}/><dataIntegrity encryptedHmacKey=\"{Convert.ToBase64String(Aes(key, Iv(h, ks, KMac), mk, true))}\" encryptedHmacValue=\"{Convert.ToBase64String(Aes(key, Iv(h, ks, KMacV), mac, true))}\"/><keyEncryptors><keyEncryptor uri=\"{P.NamespaceName}\"><p:encryptedKey spinCount=\"{Spin}\" {common(salt)} encryptedVerifierHashInput=\"{enc(KIn, ver)}\" encryptedVerifierHashValue=\"{enc(KHash, h.ComputeHash(ver))}\" encryptedKeyValue=\"{enc(KVal, key)}\"/></keyEncryptor></keyEncryptors></encryption>";
            var info = new byte[] { 4, 0, 4, 0, 0x40, 0, 0, 0 }.Concat(Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n" + xml)).ToArray();
            try { Check(StgCreateDocfile(path, 0x1012, 0, out var st)); try { Put(st, "EncryptedPackage", pkg); Spaces(st); Put(st, "EncryptionInfo", info); st.Commit(0); } finally { Marshal.ReleaseComObject(st); } }
            catch (COMException e) { throw new IOException(L.T("could_not_write_the_encrypted_document"), e); }
        }

        private static byte[] Body(HashAlgorithm h, byte[] key, byte[] salt, byte[] d, int at, int len, bool enc)
        {
            len = len / 16 * 16; var o = new byte[len]; using var a = new AesCryptoServiceProvider { Mode = CipherMode.CBC, Padding = PaddingMode.None, Key = key };
            for (int i = 0; i * Seg < len; i++) { var iv = Iv(h, salt, BitConverter.GetBytes(i)); using var t = enc ? a.CreateEncryptor(key, iv) : a.CreateDecryptor(key, iv); int n = Math.Min(Seg, len - i * Seg); var r = t.TransformFinalBlock(d, at + i * Seg, n); Buffer.BlockCopy(r, 0, o, i * Seg, n); }
            return o;
        }
        private static byte[] Base(HashAlgorithm h, byte[] salt, string pw, int spin) { var v = h.ComputeHash(salt.Concat(Encoding.Unicode.GetBytes(pw)).ToArray()); var buf = new byte[4 + v.Length]; for (int i = 0; i < spin; i++) { buf[0] = (byte)i; buf[1] = (byte)(i >> 8); buf[2] = (byte)(i >> 16); buf[3] = (byte)(i >> 24); Buffer.BlockCopy(v, 0, buf, 4, v.Length); v = h.ComputeHash(buf); } return v; }
        private static byte[] Key(HashAlgorithm h, byte[] b, byte[] block, int bits) => Fit(h.ComputeHash(b.Concat(block).ToArray()), bits / 8);
        private static byte[] Iv(HashAlgorithm h, byte[] salt, byte[] block) => Fit(h.ComputeHash(salt.Concat(block).ToArray()), 16);
        private static byte[] Fit(byte[] b, int n) { var r = Enumerable.Repeat((byte)0x36, n).ToArray(); Buffer.BlockCopy(b, 0, r, 0, Math.Min(n, b.Length)); return r; }
        private static byte[] Aes(byte[] key, byte[] iv, byte[] d, bool enc) { using var a = new AesCryptoServiceProvider { Mode = CipherMode.CBC, Padding = PaddingMode.None }; using var t = enc ? a.CreateEncryptor(key, Fit(iv, 16)) : a.CreateDecryptor(key, Fit(iv, 16)); return t.TransformFinalBlock(d, 0, d.Length); }
        private static bool Same(byte[] a, byte[] b) { if (b.Length < a.Length) return false; int d = 0; for (int i = 0; i < a.Length; i++) d |= a[i] ^ b[i]; return d == 0; }
        private static byte[] Rnd(int n) { var b = new byte[n]; using var r = RandomNumberGenerator.Create(); r.GetBytes(b); return b; }
        private static byte[] B(XElement e, string a) => Convert.FromBase64String((string)e.Attribute(a) ?? "");
        private static byte[] Hex(string s) => Enumerable.Range(0, s.Length / 2).Select(i => Convert.ToByte(s.Substring(i * 2, 2), 16)).ToArray();
        private static HashAlgorithm Hash(string n) => n switch { "SHA512" => SHA512.Create(), "SHA384" => SHA384.Create(), "SHA256" => SHA256.Create(), "SHA1" or "SHA-1" => SHA1.Create(), _ => throw new InvalidDataException(L.T("this_encryption_method_is_not_supported_2")) };
        private static HMAC Mac(string n) => n switch { "SHA512" => new HMACSHA512(), "SHA384" => new HMACSHA384(), "SHA256" => new HMACSHA256(), _ => new HMACSHA1() };

        // ---- 複合ファイル（Windows の構造化ストレージ） ----
        /// <summary>DataSpaces：暗号化という「変換」をかけたことを示す定型の記述。Word はこれが無いと壊れたファイルとみなす。</summary>
        private static void Spaces(IStorage root)
        {
            IStorage sub(IStorage p, string n) { Check(p.CreateStorage(n, 0x1012, 0, 0, out var c)); return c; }
            var ds = sub(root, "DataSpaces"); var info = sub(ds, "DataSpaceInfo"); var ti = sub(ds, "TransformInfo"); var tr = sub(ti, "StrongEncryptionTransform");
            try { Put(ds, "Version", Hex("3c0000004d006900630072006f0073006f00660074002e0043006f006e007400610069006e00650072002e004400610074006100530070006100630065007300010000000100000001000000")); Put(ds, "DataSpaceMap", Hex("08000000010000006800000001000000000000002000000045006e0063007200790070007400650064005000610063006b00610067006500320000005300740072006f006e00670045006e006300720079007000740069006f006e004400610074006100530070006100630065000000")); Put(info, "StrongEncryptionDataSpace", Hex("0800000001000000320000005300740072006f006e00670045006e006300720079007000740069006f006e005400720061006e00730066006f0072006d000000")); Put(tr, "Primary", Hex("58000000010000004c0000007b00460046003900410033004600300033002d0035003600450046002d0034003600310033002d0042004400440035002d003500410034003100430031004400300037003200340036007d004e0000004d006900630072006f0073006f00660074002e0043006f006e007400610069006e00650072002e0045006e006300720079007000740069006f006e005400720061006e00730066006f0072006d00000001000000010000000100000000000000000000000000000004000000")); foreach (var x in new[] { tr, ti, info, ds }) x.Commit(0); }
            finally { foreach (var x in new[] { tr, ti, info, ds }) Marshal.ReleaseComObject(x); }
        }
        private static byte[] Get(IStorage st, string n) { Check(st.OpenStream(n, IntPtr.Zero, 0x10, 0, out var s)); try { s.Stat(out var i, 1); var b = new byte[checked((int)i.cbSize)]; var got = Marshal.AllocHGlobal(4); try { s.Read(b, b.Length, got); if (Marshal.ReadInt32(got) != b.Length) throw new InvalidDataException(L.T("the_file_is_truncated")); } finally { Marshal.FreeHGlobal(got); } return b; } finally { Marshal.ReleaseComObject(s); } }
        private static void Put(IStorage st, string n, byte[] b) { Check(st.CreateStream(n, 0x1011, 0, 0, out var s)); try { s.Write(b, b.Length, IntPtr.Zero); } finally { Marshal.ReleaseComObject(s); } }
        private static void Check(int hr) { if (hr < 0) throw new COMException(L.T("structured_storage_error"), hr); }
        [DllImport("ole32.dll", CharSet = CharSet.Unicode)] private static extern int StgOpenStorage(string name, IStorage prio, int mode, IntPtr ex, int res, out IStorage st);
        [DllImport("ole32.dll", CharSet = CharSet.Unicode)] private static extern int StgCreateDocfile(string name, int mode, int res, out IStorage st);
        [ComImport, Guid("0000000b-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IStorage
        {
            [PreserveSig] int CreateStream([MarshalAs(UnmanagedType.LPWStr)] string n, int mode, int r1, int r2, out IStream s);
            [PreserveSig] int OpenStream([MarshalAs(UnmanagedType.LPWStr)] string n, IntPtr r1, int mode, int r2, out IStream s);
            [PreserveSig] int CreateStorage([MarshalAs(UnmanagedType.LPWStr)] string n, int mode, int r1, int r2, out IStorage s); void OpenStorage(); void CopyTo(); void MoveElementTo();
            void Commit(int flags);
        }
    }
}
