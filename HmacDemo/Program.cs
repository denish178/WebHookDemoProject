using System.Security.Cryptography;
using System.Text;

// 1. Shared secret (demo only)
string secret = "MySuperSecretKey123";

// 2. Original message
string payload = """{"employeeName":"Rahul"}""";

// 3. Convert secret and payload into bytes
byte[] keyBytes = Encoding.UTF8.GetBytes(secret);
byte[] payloadBytes = Encoding.UTF8.GetBytes(payload);

// 4. Generate HMAC-SHA256 signature
byte[] hash = HMACSHA256.HashData(keyBytes, payloadBytes);

// 5. Convert hash into hexadecimal
string signature = Convert.ToHexString(hash).ToLowerInvariant();

Console.WriteLine("Original Payload: " + payload);
Console.WriteLine("Signature: sha256=" + signature);
