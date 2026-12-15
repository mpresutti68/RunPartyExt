using System;
using System.Collections.Generic;

namespace RunParty.Contracts
{
    /// <summary>
    /// JSON File #1 uploaded manually to Simphony EMC Extension Application Content.
    /// Defines available party menus, their Simphony menu item code, and each course's allowed item codes.
    /// </summary>
    public class PartyMenusFile
    {
        public const string CurrentSchemaVersion = "1.0";
        public const string DefaultEmcContentKey = "RunPartyMenus";

        public string SchemaVersion { get; set; } = CurrentSchemaVersion;

        public DateTime GeneratedAtUtc { get; set; } = DateTime.UtcNow;

        public List<PartyMenuDefinition> Menus { get; set; } = new List<PartyMenuDefinition>();
    }

    public class PartyMenuDefinition
    {
        /// <summary>
        /// Unique menu number referenced by events in File #2 (RunPartyEvents).
        /// </summary>
        public int MenuNumber { get; set; }

        /// <summary>
        /// Display name of the menu (e.g., "Menu Degustazione Terra").
        /// </summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// Simphony Menu Item Object Number representing the menu itself on the POS check.
        /// </summary>
        public long MenuItemCode { get; set; }

        /// <summary>
        /// Ordered list of kitchen courses (portate) composing this menu.
        /// </summary>
        public List<PartyMenuCourse> KitchenCourses { get; set; } = new List<PartyMenuCourse>();

        /// <summary>
        /// Simphony Menu Item Object Numbers for beverages included/selectable with this menu.
        /// </summary>
        public List<long> Bevande { get; set; } = new List<long>();
    }

    public class PartyMenuCourse
    {
        /// <summary>
        /// Course name (e.g., "Antipasti", "Primi", "Secondi", "Dolci").
        /// </summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// Simphony Menu Item Object Numbers that can compose this course.
        /// </summary>
        public List<long> ItemCodes { get; set; } = new List<long>();
    }
}
