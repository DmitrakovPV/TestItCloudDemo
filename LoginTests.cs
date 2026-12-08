using NUnit.Framework;
using CustomTestItAdapter;
using System.Diagnostics;

[assembly: TestItListener] 

namespace TestItCloudDemo
{
    [TestFixture]
    public class LoginTests
    {
        [Test]
        [ExternalId("login_success_001")]
        [WorkItemIds("27")]
        public void TestLoginSuccess()
        {
            Assert.Pass("Тест успешно прошел.");
        }

        [Test]
        [ExternalId("login_failure_002")]
        [WorkItemIds("27")]
        public void TestLoginFailure()
        {
            using var activity = new Activity("TestExecution").Start();
            Assert.Fail("Ошибка валидации ответа от PaymentService: Expected 200 OK, but got 500.");
        }
    }
}