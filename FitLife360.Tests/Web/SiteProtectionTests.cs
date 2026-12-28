using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web;
using System.Web.Mvc;
using FitLife360.Web;
using FitLife360.Web.Controllers;
using FitLife360.Web.Infrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FitLife360.Tests.Web
{
    [TestClass]
    public class SiteProtectionTests
    {
        private static readonly ISet<string> NoProxy = new HashSet<string>();
        private static readonly ISet<string> Proxy = new HashSet<string> { "10.0.0.1", "10.0.0.2" };

        [TestMethod]
        public void ForwardedAddress_CountsOnlyFromAKnownProxy()
        {
            Assert.AreEqual("203.0.113.5", ClientConnection.Address("203.0.113.5", "1.2.3.4", NoProxy));
            Assert.AreEqual("203.0.113.5", ClientConnection.Address("203.0.113.5", "1.2.3.4", Proxy));
            Assert.AreEqual("198.51.100.7", ClientConnection.Address("10.0.0.1", "198.51.100.7", Proxy));
            Assert.AreEqual("198.51.100.7", ClientConnection.Address("10.0.0.1", "1.2.3.4, 198.51.100.7:5123, 10.0.0.2", Proxy), "the visitor's own text in front is ignored");
            Assert.AreEqual("10.0.0.1", ClientConnection.Address("10.0.0.1", null, Proxy));
        }

        [TestMethod]
        public void OneIPv6Connection_IsOneAddress()
        {
            var first = ClientConnection.Address("2001:db8:1:2::1", null, NoProxy);
            Assert.AreEqual(first, ClientConnection.Address("2001:db8:1:2:ffff:1:2:3", null, NoProxy));
            Assert.AreNotEqual(first, ClientConnection.Address("2001:db8:1:3::1", null, NoProxy));
            Assert.AreEqual("192.0.2.1", ClientConnection.Address("::ffff:192.0.2.1", null, NoProxy));
        }

        [TestMethod]
        public void DeviceCookie_IsForOneAccount_AndCantBeForgedOrOutlived()
        {
            var now = DateTime.UtcNow;
            var cookie = DeviceCookie.Protect("anna", "browser", now.AddDays(1));
            Assert.AreEqual("browser", DeviceCookie.Unprotect(cookie, "anna", now));
            Assert.IsNull(DeviceCookie.Unprotect(cookie, "ben", now));
            Assert.IsNull(DeviceCookie.Unprotect(cookie, null, now));
            Assert.IsNull(DeviceCookie.Unprotect(cookie, "anna", now.AddDays(2)));
            foreach (var bad in new[] { null, "", "x", "anna|browser|9", cookie.Substring(4), "A" + cookie.Substring(1, cookie.Length - 2) + "9" })
            {
                Assert.IsNull(DeviceCookie.Unprotect(bad, "anna", now), bad);
            }
        }

        [TestMethod]
        public void ErrorLog_KeepsThePlace_ButNoMessage()
        {
            var folder = Path.Combine(Path.GetTempPath(), "fl-errors-" + Guid.NewGuid().ToString("N"));
            try
            {
                var path = Path.Combine(folder, "errors.log");
                var log = new ErrorLog(path, 2000, 2);
                string id;
                try
                {
                    try
                    {
                        throw new FormatException("password=Secret-1! anna@example.test");
                    }
                    catch (Exception inner)
                    {
                        throw new InvalidOperationException("weight 92 kg of anna@example.test", inner);
                    }
                }
                catch (Exception ex)
                {
                    id = log.Write(ex, null);
                }

                var text = File.ReadAllText(path);
                StringAssert.Contains(text, id);
                StringAssert.Contains(text, "System.InvalidOperationException");
                StringAssert.Contains(text, "caused by System.FormatException");
                StringAssert.Contains(text, nameof(ErrorLog_KeepsThePlace_ButNoMessage));
                Assert.IsFalse(text.Contains("Secret") || text.Contains("anna") || text.Contains("92"));

                for (var i = 0; i < 100; i++)
                {
                    log.Warn("test " + i);
                    log.Write(new Exception(), null);
                }

                CollectionAssert.AreEquivalent(new[] { "errors.log", "errors.1.log", "errors.2.log" }, Directory.GetFiles(folder).Select(Path.GetFileName).ToArray());
                Assert.IsTrue(Directory.GetFiles(folder).All(f => new FileInfo(f).Length < 3000), "the log can't fill the disk");
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [TestMethod]
        public void Errors_GetTheRightStatus()
        {
            Assert.AreEqual(404, SiteErrors.StatusOf(new HttpException(404, "x")));
            Assert.AreEqual(400, SiteErrors.StatusOf(new HttpException(400, "x")));
            Assert.AreEqual(400, SiteErrors.StatusOf(new HttpRequestValidationException()));
            Assert.AreEqual(500, SiteErrors.StatusOf(new HttpException("x")));
            Assert.AreEqual(500, SiteErrors.StatusOf(new ArgumentException()));
            Assert.AreEqual(500, SiteErrors.StatusOf(new InvalidOperationException()));
        }

        [TestMethod]
        public void EveryUnhandledControllerError_IsLogged()
        {
            var filters = new GlobalFilterCollection();
            FilterConfig.RegisterGlobalFilters(filters);
            Assert.AreEqual(1, filters.Count(f => f.Instance is LogErrorsAttribute));
            Assert.AreEqual(1, filters.Count(f => f.Instance is HandleErrorAttribute), "a second one would hide errors from the log");
        }
    }
}
