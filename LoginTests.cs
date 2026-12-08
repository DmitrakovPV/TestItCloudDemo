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
            // ... код с Assert.Fail ...
        }
    }
}