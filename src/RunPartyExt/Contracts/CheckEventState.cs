using System;
using System.Collections.Generic;

namespace RunParty.Contracts
{
    /// <summary>
    /// State persisted inside Simphony Check Extension Data by RunPartyExt
    /// to track sold vs. already-ordered quantities per course on an open check.
    /// </summary>
    public class CheckEventState
    {
        public const string ExtensionDataName = "RunPartyEventState";

        public string EventDate { get; set; } = string.Empty;

        public string Description { get; set; } = string.Empty;

        public int Tavolo { get; set; }

        public int MenuNumber { get; set; }

        public string MenuName { get; set; } = string.Empty;

        public long MenuItemCode { get; set; }

        public int ParticipantsCount { get; set; }

        public string Notes { get; set; } = string.Empty;

        public List<CheckCourseState> KitchenCourses { get; set; } = new List<CheckCourseState>();

        public List<CheckCourseItemState> Bevande { get; set; } = new List<CheckCourseItemState>();
    }

    public class CheckCourseState
    {
        public string CourseName { get; set; } = string.Empty;

        public List<CheckCourseItemState> Items { get; set; } = new List<CheckCourseItemState>();
    }

    public class CheckCourseItemState
    {
        public long ItemCode { get; set; }

        public int SoldQuantity { get; set; }

        public int OrderedQuantity { get; set; }

        public int RemainingQuantity => Math.Max(0, SoldQuantity - OrderedQuantity);
    }
}
