using System;

namespace GaleriePhotos.Models;

public sealed class PhotoTaggingJob
{
    public long Id { get; set; }
    public int PhotoId { get; set; }
    public required Photo Photo { get; set; }
    public Guid Revision { get; set; }
    public required string PipelineVersion { get; set; }
    public int Priority { get; set; }
    public int Attempts { get; set; }
    public Guid? LeaseId { get; set; }
    public DateTime AvailableAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public string? LastError { get; set; }
}

public sealed class PhotoTag
{
    public long JobId { get; set; }
    public PhotoTaggingJob Job { get; set; } = null!;
    public string Label { get; set; } = null!;
    public double? Score { get; set; }
}
