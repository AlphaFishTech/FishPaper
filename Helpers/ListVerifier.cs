using System;
using System.Security.Cryptography;

namespace FishPaper
{
    /// <summary>
    /// 壁纸列表签名校验。
    /// 发布侧：tools/ListBuilder 用 RSA-2048（PKCS1v15 + SHA256）对 list.xml 字节签名，
    /// 同时产出 list.xml.sha256；私钥只保存在开发者本机（tools/keys，不入库）。
    /// 应用侧：下载 list.xml + list.xml.sig + list.xml.sha256 后，先比对 SHA256，
    /// 再用内置公钥验证 RSA 签名，两者都通过才接受列表，防止下载源被篡改或植入恶意内容。
    /// </summary>
    public static class ListVerifier
    {
        // 与 tools/keys/list_signing_pub.xml 保持一致（RSAKeyValue 公钥 XML）。
        // 更换签名密钥时，必须同步更新此处并重新发布版本。
        private const string PublicKeyXml =
            "<RSAKeyValue><Modulus>ybYP8CUgXM8xSFRzQ2txnllwI9r2Ringbnx9LZFRZbOtktvEgdycsQiGxrXxjFg8706D+XHM3ntuJfphao2X86e6JNJGoN9nqVR6Y+UA/sfLWJlN6sYQJ+avB2BcZK9U4IxxeNjR6Mj6ap8XJGOviIQqkb6Rb94jrKkgshZmfuOIWxmwRIfnLL2xqxlCdMom0MHzITf/AEJ5RxjHccdBwKbym2cILOxgBJE6A8t08i545aK6TguM7HYABBn4mZaTXLw1WdTzV/pDz4NT7XLsTOPnLHVsLCqdQKKqces+cumk0xPPLVY7oKqa+tjW0X2yc/nSzBeBYC6mYbT7Pu6JGQ==</Modulus><Exponent>AQAB</Exponent></RSAKeyValue>";

        /// <summary>
        /// 校验 list.xml 内容。
        /// </summary>
        /// <param name="listBytes">下载到的 list.xml 原始字节（必须与签名时字节完全一致）。</param>
        /// <param name="signatureBase64">list.xml.sig 的 Base64 内容。</param>
        /// <param name="sha256Hex">list.xml.sha256 内容（兼容 "hash  filename" 格式）。</param>
        /// <returns>校验是否通过。</returns>
        public static bool Verify(byte[] listBytes, string signatureBase64, string sha256Hex)
        {
            if (listBytes == null || listBytes.Length == 0) return false;

            // 1. SHA256 快速校验（有提供则必须一致）
            if (!string.IsNullOrWhiteSpace(sha256Hex))
            {
                var expected = sha256Hex.Trim().Split(' ')[0].Trim().ToLowerInvariant();
                var actual = Convert.ToHexString(SHA256.HashData(listBytes)).ToLowerInvariant();
                if (expected.Length != 64 || !string.Equals(actual, expected, StringComparison.Ordinal))
                    return false;
            }

            // 2. RSA 验签（必须提供且必须有效）
            if (string.IsNullOrWhiteSpace(signatureBase64)) return false;
            try
            {
                using var rsa = RSA.Create();
                rsa.FromXmlString(PublicKeyXml);
                var sig = Convert.FromBase64String(signatureBase64.Trim());
                return rsa.VerifyData(listBytes, sig, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            }
            catch
            {
                return false;
            }
        }
    }
}
