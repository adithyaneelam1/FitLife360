using System;
using System.Web;
using System.Web.Mvc;
using System.Web.Routing;
using FitLife360.Web.Infrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FitLife360.Tests.Web
{
    [TestClass]
    public class AntiForgeryErrorAttributeTests
    {
        private sealed class FakeResponse : HttpResponseBase
        {
            public override int StatusCode { get; set; } = 200;

            public override bool TrySkipIisCustomErrors { get; set; }
        }

        private sealed class FakeRequest : HttpRequestBase
        {
            public override string RawUrl => "/setup";
        }

        private sealed class FakeContext : HttpContextBase
        {
            private readonly FakeResponse _response = new FakeResponse();
            private readonly FakeRequest _request = new FakeRequest();

            public override HttpResponseBase Response => _response;

            public override HttpRequestBase Request => _request;
        }

        private sealed class DummyController : Controller
        {
        }

        private static ExceptionContext Context(Exception exception)
        {
            var controllerContext = new ControllerContext(new FakeContext(), new RouteData(), new DummyController());
            return new ExceptionContext(controllerContext, exception);
        }

        [TestMethod]
        public void RefusedHtmlText_BecomesFriendly400_AndOtherErrorsAreUntouched()
        {
            var refused = Context(new HttpRequestValidationException("A potentially dangerous value was detected."));
            new RequestValidationErrorAttribute().OnException(refused);
            Assert.IsTrue(refused.ExceptionHandled);
            Assert.AreEqual(400, refused.HttpContext.Response.StatusCode);
            Assert.AreEqual(RequestValidationErrorAttribute.ViewName, ((ViewResult)refused.Result).ViewName);

            var other = Context(new InvalidOperationException());
            new RequestValidationErrorAttribute().OnException(other);
            Assert.IsFalse(other.ExceptionHandled);
        }

        [TestMethod]
        public void RejectedToken_BecomesFriendly400_AndRequestStaysRejected()
        {
            var context = Context(new HttpAntiForgeryException("The provided anti-forgery token was meant for a different claims-based user than the current user."));

            new AntiForgeryErrorAttribute().OnException(context);

            Assert.IsTrue(context.ExceptionHandled);
            Assert.AreEqual(400, context.HttpContext.Response.StatusCode);
            Assert.IsTrue(context.HttpContext.Response.TrySkipIisCustomErrors);
            var view = context.Result as ViewResult;
            Assert.IsNotNull(view);
            Assert.AreEqual(AntiForgeryErrorAttribute.ViewName, view.ViewName);
            Assert.AreEqual("/setup", view.ViewData["ReturnPath"]);
        }

        [TestMethod]
        public void OtherExceptions_AreLeftToTheNormalErrorHandling()
        {
            var context = Context(new InvalidOperationException("boom"));

            new AntiForgeryErrorAttribute().OnException(context);

            Assert.IsFalse(context.ExceptionHandled);
            Assert.IsInstanceOfType(context.Result, typeof(EmptyResult));
            Assert.AreEqual(200, context.HttpContext.Response.StatusCode);
        }

        [TestMethod]
        public void RunsBeforeHandleErrorAttribute()
        {
            // Exception filters run in reverse order, so the higher Order runs first.
            Assert.IsTrue(new AntiForgeryErrorAttribute().Order > new HandleErrorAttribute().Order);
        }
    }
}
