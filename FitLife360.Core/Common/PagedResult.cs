using System.Collections.Generic;

namespace FitLife360.Core.Common
{
    public class PagedResult<T>
    {
        public IReadOnlyList<T> Items { get; set; } = new List<T>();

        public int Page { get; set; } = 1;

        public int PageSize { get; set; }

        public int TotalCount { get; set; }

        public int TotalPages => PageSize <= 0 ? 0 : (TotalCount + PageSize - 1) / PageSize;

        public bool HasPrevious => Page > 1;

        public bool HasNext => Page < TotalPages;

        /// <summary>1-based index of the first item on this page (0 when empty).</summary>
        public int FirstItem => TotalCount == 0 ? 0 : ((Page - 1) * PageSize) + 1;

        public int LastItem => TotalCount == 0 ? 0 : FirstItem + Items.Count - 1;
    }
}
