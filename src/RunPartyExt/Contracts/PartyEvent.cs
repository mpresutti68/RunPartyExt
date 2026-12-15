using System;
using System.Collections.Generic;

namespace RunParty.Contracts
{
    /// <summary>
    /// Represents a single sold event in JSON File #2 (RunPartyEvents).
    /// </summary>
    public class PartyEvent
    {
        /// <summary>
        /// Event date.
        /// </summary>
        public DateTime EventDate { get; set; } = DateTime.Today;

        /// <summary>
        /// Event description shown in BO and on POS selection list.
        /// </summary>
        public string Description { get; set; } = string.Empty;

        /// <summary>
        /// Simphony table number to open on POS (0 = open check by name / standard check).
        /// </summary>
        public int Tavolo { get; set; }

        /// <summary>
        /// Menu number sold (references <see cref="PartyMenuDefinition.MenuNumber"/> in File #1).
        /// </summary>
        public int MenuNumber { get; set; }

        /// <summary>
        /// Number of participants / guests for this event.
        /// </summary>
        public int ParticipantsCount { get; set; }

        /// <summary>
        /// One entry per kitchen course of the sold menu, with quantities sold per item code.
        /// </summary>
        public List<PartyEventCourse> KitchenCourses { get; set; } = new List<PartyEventCourse>();

        /// <summary>
        /// Sold beverage quantities per item code (referencing menu <c>bevande</c>).
        /// </summary>
        public List<PartyEventCourseItem> Bevande { get; set; } = new List<PartyEventCourseItem>();

        /// <summary>
        /// Free-text event notes.
        /// </summary>
        public string Notes { get; set; } = string.Empty;
    }

    public class PartyEventCourse
    {
        public string CourseName { get; set; } = string.Empty;

        public List<PartyEventCourseItem> Items { get; set; } = new List<PartyEventCourseItem>();
    }

    public class PartyEventCourseItem
    {
        public long ItemCode { get; set; }

        public int Quantity { get; set; }
    }
}
