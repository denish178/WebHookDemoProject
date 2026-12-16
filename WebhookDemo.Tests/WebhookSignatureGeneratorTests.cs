using System.Security.Cryptography;
using System.Text;
using EmployeeManagement.API.Security;

namespace WebhookDemo.Tests;

public class WebhookSignatureGeneratorTests
{
    [Fact]
    public void GenerateSignature_ValidPayload_ReturnsSignature()
    {
        // Arrange
        byte[] payload = Encoding.UTF8.GetBytes(
            """{"eventId":"123","eventType":"EmployeeCreated"}""");

        byte[] secretBytes = RandomNumberGenerator.GetBytes(32);
        string secret = Convert.ToBase64String(secretBytes);

        long timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        // Act
        string signature =
            WebhookSignatureGenerator.GenerateSignature(
                payload, secret, timestamp);

        // Assert
        Assert.StartsWith("sha256=", signature);
        Assert.Equal(71, signature.Length);
    }

    [Fact]
    public void GenerateSignature_SameInput_ReturnsSameSignature()
    {
        // Arrange
        byte[] payload = Encoding.UTF8.GetBytes(
            """{"eventId":"123"}""");

        string secret = Convert.ToBase64String(
            Encoding.UTF8.GetBytes("my-test-secret"));

        long timestamp = 1760000000;

        // Act
        string firstSignature =
            WebhookSignatureGenerator.GenerateSignature(
                payload, secret, timestamp);

        string secondSignature =
            WebhookSignatureGenerator.GenerateSignature(
                payload, secret, timestamp);

        // Assert
        Assert.Equal(firstSignature, secondSignature);
    }

    [Fact]
    public void GenerateSignature_DifferentTimestamp_ReturnsDifferentSignature()
    {
        // Arrange
        byte[] payload = Encoding.UTF8.GetBytes(
            """{"eventId":"123"}""");

        string secret = Convert.ToBase64String(
            Encoding.UTF8.GetBytes("my-test-secret"));

        long firstTimestamp = 1760000000;
        long secondTimestamp = 1760000001;

        // Act
        string firstSignature =
            WebhookSignatureGenerator.GenerateSignature(
                payload, secret, firstTimestamp);

        string secondSignature =
            WebhookSignatureGenerator.GenerateSignature(
                payload, secret, secondTimestamp);

        // Assert
        Assert.NotEqual(firstSignature, secondSignature);
    }

    [Fact]
    public void GenerateSignature_InvalidBase64Secret_ThrowsFormatException()
    {
        // Arrange
        byte[] payload = Encoding.UTF8.GetBytes(
            """{"eventId":"123"}""");

        string invalidSecret = "not-valid-base64";

        long timestamp = 1760000000;

        // Act & Assert
        Assert.Throws<FormatException>(() =>
            WebhookSignatureGenerator.GenerateSignature(
                payload, invalidSecret, timestamp));
    }
}
