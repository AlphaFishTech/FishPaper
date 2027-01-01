// 签名闭环冒烟测试：验证 res 目录下的 list.xml 能被内置公钥校验通过。
// 用法: dotnet run --project tools/SigTest -- <list.xml> <list.xml.sig> <list.xml.sha256> <keys/list_signing_pub.xml>
using System.Security.Cryptography;

var listPath = args.Length > 0 ? args[0] : "K:/../alphafishtech.github.io/res/list.xml";
var sigPath = args.Length > 1 ? args[1] : "K:/../alphafishtech.github.io/res/list.xml.sig";
var shaPath = args.Length > 2 ? args[2] : "K:/../alphafishtech.github.io/res/list.xml.sha256";
var pubPath = args.Length > 3 ? args[3] : "tools/keys/list_signing_pub.xml";

var bytes = File.ReadAllBytes(listPath);
var sig = Convert.FromBase64String(File.ReadAllText(sigPath).Trim());
var shaLine = File.ReadAllText(shaPath).Trim().Split(' ')[0];
var pubXml = File.ReadAllText(pubPath);

var shaActual = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
Console.WriteLine($"SHA256 match: {string.Equals(shaActual, shaLine, StringComparison.Ordinal)}");

using var rsa = RSA.Create();
rsa.FromXmlString(pubXml);
var valid = rsa.VerifyData(bytes, sig, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
Console.WriteLine($"RSA signature valid: {valid}");

// 篡改测试：改一个字节后验签必须失败
var tampered = (byte[])bytes.Clone();
tampered[^1] ^= 0xFF;
var tamperValid = rsa.VerifyData(tampered, sig, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
Console.WriteLine($"Tampered signature rejected: {!tamperValid}");
