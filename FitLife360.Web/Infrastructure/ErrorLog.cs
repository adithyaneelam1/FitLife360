using System;
using System.Data.Entity.Validation;
using System.Data.SqlClient;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Web;

namespace FitLife360.Web.Infrastructure
{
    /// <summary>
    /// Unexpected errors in App_Data\errors.log. An entry has the kind of error, the place in the code and
    /// the page's controller and action. It never has the error's own message, the address with its values,
    /// form fields, cookies or the person: those can hold emails, passwords, reset codes or health records.
    /// </summary>
    public sealed class ErrorLog
    {
        private const int MaxDepth = 6;
        private const int MaxStackLength = 8000;

        // Missing table, column or procedure, time-out, no connection: these texts name only database objects or servers.
        private static readonly int[] SqlNumbersWithSafeText = { -2, 53, 207, 208, 2812 };

        private readonly object _gate = new object();
        private readonly string _path;
        private readonly long _maxBytes;
        private readonly int _oldFiles;

        public ErrorLog(string path, long maxBytes = 5 * 1024 * 1024, int oldFiles = 4)
        {
            _path = path;
            _maxBytes = maxBytes;
            _oldFiles = oldFiles;
        }

        public static ErrorLog Current { get; set; }

        /// <summary>Writes the error once for each request and returns the number shown to the visitor.</summary>
        public string Write(Exception error, HttpContextBase context)
        {
            const string idKey = "FitLife360.ErrorId";
            if (context?.Items[idKey] is string known)
            {
                return known;
            }

            var id = Guid.NewGuid().ToString("N").Substring(0, 8).ToUpperInvariant();
            if (context != null)
            {
                context.Items[idKey] = id;
            }

            Append("ERROR " + id + " " + Describe(context) + Environment.NewLine + Describe(error));
            return id;
        }

        /// <summary>For events that are not errors. The text must not hold personal data.</summary>
        public void Warn(string text) => Append("WARNING " + text + Environment.NewLine);

        public static string Describe(Exception error)
        {
            var text = new StringBuilder();
            for (var depth = 0; error != null && depth < MaxDepth; depth++, error = error.InnerException)
            {
                text.Append(depth == 0 ? "  " : "  caused by ").Append(error.GetType().FullName).Append(" 0x").Append(error.HResult.ToString("X8", CultureInfo.InvariantCulture));
                if (error is SqlException sql)
                {
                    text.Append(" SQL error ").Append(sql.Number);
                    if (SqlNumbersWithSafeText.Contains(sql.Number))
                    {
                        text.Append(": ").Append(sql.Message.Replace("\r", " ").Replace("\n", " "));
                    }
                }
                else if (error is DbEntityValidationException invalid)
                {
                    text.Append(" fields: ").Append(string.Join(", ", invalid.EntityValidationErrors.SelectMany(e => e.ValidationErrors.Select(v => e.Entry.Entity.GetType().Name + "." + v.PropertyName))));
                }
                else if (error is HttpParseException parse)
                {
                    text.Append(" ").Append(Path.GetFileName(parse.FileName)).Append(" line ").Append(parse.Line);
                }

                text.AppendLine();
                var stack = error.StackTrace;
                if (!string.IsNullOrEmpty(stack))
                {
                    text.AppendLine(stack.Length > MaxStackLength ? stack.Substring(0, MaxStackLength) : stack);
                }
            }

            return text.ToString();
        }

        private static string Describe(HttpContextBase context)
        {
            if (context == null)
            {
                return "outside a request";
            }

            var route = context.Request.RequestContext?.RouteData;
            var method = context.Request.HttpMethod;
            return (new[] { "GET", "HEAD", "POST" }.Contains(method) ? method : "other method") + " "
                + (route?.Values["controller"] == null ? "no page" : Name(route.DataTokens["area"]) + Name(route.Values["controller"]) + Name(route.Values["action"]))
                + (context.User?.Identity?.IsAuthenticated == true ? " signed in" : " visitor");
        }

        // Controller and action come from the address, so anything unusual is left out.
        private static string Name(object value)
        {
            var text = value as string;
            return text == null ? string.Empty : "/" + (text.Length <= 40 && text.All(char.IsLetterOrDigit) ? text : "?");
        }

        private void Append(string text)
        {
            text = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "Z " + text;
            try
            {
                lock (_gate)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(_path));
                    if (File.Exists(_path) && new FileInfo(_path).Length >= _maxBytes)
                    {
                        MakeRoom();
                    }

                    File.AppendAllText(_path, text);
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                WriteToWindows(text);
            }
        }

        private void MakeRoom()
        {
            for (var number = _oldFiles; number >= 1; number--)
            {
                var from = number == 1 ? _path : Old(number - 1);
                if (File.Exists(from))
                {
                    File.Delete(Old(number));
                    File.Move(from, Old(number));
                }
            }
        }

        private string Old(int number) => Path.ChangeExtension(_path, "." + number + ".log");

        private static void WriteToWindows(string text)
        {
            try
            {
                EventLog.WriteEntry(".NET Runtime", "FitLife360 " + text, EventLogEntryType.Error, 1000);
            }
            catch (Exception)
            {
                // Logging must never cause a second error.
            }
        }
    }
}
