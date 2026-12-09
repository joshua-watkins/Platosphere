namespace PlateCarree.ViewModel
{
    /// <summary>The answer to "Save changes?" before a tab with unsaved changes closes.</summary>
    public enum SaveChoice
    {
        /// <summary>Keep the tab open: nothing is closed.</summary>
        Cancel,
        Save,
        DontSave,
    }
}
