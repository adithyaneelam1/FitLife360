using System.Collections.Generic;
using System.Linq;

namespace FitLife360.Core.Common
{
    public enum OperationErrorKind
    {
        None = 0,
        Validation = 1,
        NotFound = 2,
        Forbidden = 3,

        /// <summary>State conflict, e.g. someone else saved first or the item is archived.</summary>
        Conflict = 4
    }

    /// <summary>Outcome of a business operation. Expected failures are results, not exceptions.</summary>
    public class OperationResult
    {
        protected OperationResult(OperationErrorKind kind, IEnumerable<string> errors)
        {
            ErrorKind = kind;
            Errors = (errors ?? Enumerable.Empty<string>()).ToList();
        }

        public bool Succeeded => ErrorKind == OperationErrorKind.None;

        public OperationErrorKind ErrorKind { get; }

        public IReadOnlyList<string> Errors { get; }

        public static OperationResult Success() => new OperationResult(OperationErrorKind.None, null);

        public static OperationResult Invalid(params string[] errors) => new OperationResult(OperationErrorKind.Validation, errors);

        public static OperationResult Invalid(IEnumerable<string> errors) => new OperationResult(OperationErrorKind.Validation, errors);

        public static OperationResult NotFound(string error) => new OperationResult(OperationErrorKind.NotFound, new[] { error });

        public static OperationResult Forbidden(string error) => new OperationResult(OperationErrorKind.Forbidden, new[] { error });

        public static OperationResult Conflict(string error) => new OperationResult(OperationErrorKind.Conflict, new[] { error });

        public override string ToString() => Succeeded ? "Success" : ErrorKind + ": " + string.Join(" ", Errors);
    }

    public class OperationResult<T> : OperationResult
    {
        private OperationResult(OperationErrorKind kind, IEnumerable<string> errors, T value)
            : base(kind, errors)
        {
            Value = value;
        }

        public T Value { get; }

        public static OperationResult<T> Success(T value) => new OperationResult<T>(OperationErrorKind.None, null, value);

        public static OperationResult<T> From(OperationResult failure) => new OperationResult<T>(failure.ErrorKind, failure.Errors, default(T));

        public new static OperationResult<T> Invalid(params string[] errors) => new OperationResult<T>(OperationErrorKind.Validation, errors, default(T));

        public new static OperationResult<T> Invalid(IEnumerable<string> errors) => new OperationResult<T>(OperationErrorKind.Validation, errors, default(T));

        public new static OperationResult<T> NotFound(string error) => new OperationResult<T>(OperationErrorKind.NotFound, new[] { error }, default(T));

        public new static OperationResult<T> Forbidden(string error) => new OperationResult<T>(OperationErrorKind.Forbidden, new[] { error }, default(T));

        public new static OperationResult<T> Conflict(string error) => new OperationResult<T>(OperationErrorKind.Conflict, new[] { error }, default(T));
    }
}
