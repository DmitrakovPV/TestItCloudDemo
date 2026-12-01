using NUnit.Framework;
using Tms.Adapter.Attributes;

namespace TestItCloudDemo;

[TestFixture]
public class LoginTests
{
    [Test]
    [ExternalId("login_success_001")]
    [DisplayName("Успешный вход с валидными данными")]
    public void TestLoginSuccess()
    {
        var result = Authenticate("admin", "password123");
        Assert.That(result, Is.True, "Авторизация должна пройти успешно");
    }

    [Test]
    [ExternalId("login_failure_002")]
    [DisplayName("Отказ при неверном пароле")]
    [WorkItemIds("27")]
    public void TestLoginFailure()
    {
        var result = Authenticate("admin", "wrong_password");
        Assert.That(result, Is.False, "Авторизация с неверным паролем должна провалиться");
    }

    private bool Authenticate(string user, string pass) 
        => user == "admin" && pass == "password123";
}