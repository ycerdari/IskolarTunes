namespace IskolarTunes.Models;

// The public controls reference a note, never the sender's identity.
public sealed class DedicationPreference
{
    public int Id { get; set; }
    public required string ViewerId { get; set; }
    public required string SenderId { get; set; }
    public int SourceNoteId { get; set; }
    public bool Blocked { get; set; }
}
