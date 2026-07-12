using System;
using System.Collections.Generic;

namespace WalletApp.Application.DTOs
{
    /// <summary>A single page of results plus the totals needed for client-side paging.</summary>
    public sealed record PagedResult<T>(
        IReadOnlyList<T> Items,
        int Page,
        int PageSize,
        int TotalCount)
    {
        public int TotalPages => PageSize > 0 ? (int)Math.Ceiling((double)TotalCount / PageSize) : 0;

        /// <summary>Clamps client-supplied paging to sane bounds (page >= 1, 1 <= size <= 100).</summary>
        public static (int Page, int PageSize) Normalize(int page, int pageSize)
        {
            if (page < 1) page = 1;
            if (pageSize is < 1 or > 100) pageSize = 20;
            return (page, pageSize);
        }
    }
}
