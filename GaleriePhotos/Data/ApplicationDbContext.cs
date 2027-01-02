using GaleriePhotos.Models;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Pgvector;
using System.Linq;

namespace GaleriePhotos.Data
{
    public class ApplicationDbContext : IdentityDbContext<ApplicationUser>
    {
        public DbSet<Photo> Photos { get; set; } = null!;
        public DbSet<PhotoTaggingJob> PhotoTaggingJobs { get; set; } = null!;
        public DbSet<PhotoTag> PhotoTags { get; set; } = null!;
        public DbSet<PhotoDirectory> PhotoDirectories { get; set; } = null!;
        public DbSet<Gallery> Galleries { get; set; } = null!;
        public DbSet<GalleryMember> GalleryMembers { get; set; } = null!;
        public DbSet<GalleryDirectoryVisibility> GalleryDirectoryVisibilities { get; set; } = null!;
        public DbSet<Face> Faces { get; set; } = null!;
        public DbSet<FaceName> FaceNames { get; set; } = null!;
        public DbSet<Place> Places { get; set; } = null!;
        public DbSet<BackgroundServiceState> BackgroundServiceStates { get; set; } = null!;
        public DbSet<GalleryRecentSearch> GalleryRecentSearches { get; set; } = null!;
        public DbSet<PhotoFavorite> PhotoFavorites { get; set; } = null!;
        public DbSet<PhotoCollection> PhotoCollections { get; set; } = null!;
        public DbSet<PhotoCollectionPhoto> PhotoCollectionPhotos { get; set; } = null!;

        public ApplicationDbContext(
            DbContextOptions options) : base(options)
        {
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // Configure pgvector extension
            modelBuilder.HasPostgresExtension("vector");

            modelBuilder.Entity<Photo>(entity =>
            {
                entity.HasIndex(e => new { e.DirectoryId, e.FileName }).IsUnique();
                entity.HasIndex(x => x.DirectoryId);
                entity.HasIndex(x => x.PlaceId).IsUnique(false);
                entity.HasIndex(x => x.DateTime);
                entity.HasIndex(x => new { x.DateTime, x.PlaceId });
                entity.HasIndex(x => new { x.Latitude, x.Longitude });

                entity.HasOne(e => e.Place)
                    .WithMany()
                    .HasForeignKey(e => e.PlaceId)
                    .OnDelete(DeleteBehavior.SetNull);
            });

            modelBuilder.Entity<PhotoTaggingJob>(entity =>
            {
                entity.Property(e => e.PipelineVersion).HasMaxLength(80);
                entity.Property(e => e.LastError).HasMaxLength(300);
                entity.HasIndex(e => new { e.PhotoId, e.Revision, e.PipelineVersion }).IsUnique();
                entity.HasIndex(e => new { e.PipelineVersion, e.AvailableAt })
                    .HasFilter("\"CompletedAt\" IS NULL");
                entity.HasIndex(e => e.LeaseId);
            });

            modelBuilder.Entity<PhotoTag>(entity =>
            {
                entity.HasKey(e => new { e.JobId, e.Label });
                entity.Property(e => e.Label).HasMaxLength(64);
            });

            modelBuilder.Entity<PhotoDirectory>(entity =>
            {
                entity.HasIndex(e => new { e.GalleryId, e.Path }).IsUnique();
                entity.HasIndex(x => x.GalleryId);
                entity.HasOne(e => e.CoverPhoto)
                    .WithMany()
                    .HasForeignKey(e => e.CoverPhotoId)
                    .OnDelete(DeleteBehavior.SetNull);
            });

            modelBuilder.Entity<BackgroundServiceState>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasMaxLength(128);
                entity.Property(e => e.State).HasColumnType("jsonb");
            });

            modelBuilder.Entity<GalleryRecentSearch>(entity =>
            {
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Query)
                    .IsRequired()
                    .HasMaxLength(256);

                entity.Property(e => e.CreatedAtUtc)
                    .IsRequired();

                entity.HasIndex(e => new { e.GalleryId, e.UserId, e.CreatedAtUtc });

                entity.HasIndex(e => new { e.GalleryId, e.UserId, e.Query })
                    .IsUnique();

                entity.HasOne(e => e.Gallery)
                    .WithMany(g => g.RecentSearches)
                    .HasForeignKey(e => e.GalleryId)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(e => e.User)
                    .WithMany(u => u.RecentSearches)
                    .HasForeignKey(e => e.UserId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            // Configure Face entity
            modelBuilder.Entity<Face>(entity =>
            {
                entity.HasKey(e => e.Id);

                entity.HasOne(e => e.Photo)
                    .WithMany()
                    .HasForeignKey(e => e.PhotoId)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(e => e.FaceName)
                    .WithMany(fn => fn.Faces)
                    .HasForeignKey(e => e.FaceNameId)
                    .OnDelete(DeleteBehavior.SetNull);

                entity.HasIndex(e => e.PhotoId);
                entity.HasIndex(e => e.FaceNameId);
                entity.HasIndex(x => x.Embedding)
                .HasMethod("ivfflat")
                .HasOperators("vector_l2_ops");
            });

            // Configure FaceName entity
            modelBuilder.Entity<FaceName>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Name).IsRequired();
                entity.HasIndex(e => new { e.GalleryId, e.Name }).IsUnique();
            });

            // Configure Place entity
            modelBuilder.Entity<Place>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Name).IsRequired();
                entity.HasIndex(e => e.GalleryId);
                entity.HasIndex(e => new { e.GalleryId, e.Name });
                entity.HasIndex(e => new { e.GalleryId, e.OsmPlaceId });
                entity.HasIndex(e => new { e.GalleryId, e.OsmType, e.OsmId });
                entity.HasIndex(e => e.ParentId);
                entity.HasIndex(e => e.Type);
                entity.HasIndex(e => e.CoverPhotoId);

                entity.HasOne(e => e.Gallery)
                    .WithMany()
                    .HasForeignKey(e => e.GalleryId)
                    .OnDelete(DeleteBehavior.Cascade);

                // Self-referencing relationship for parent-child hierarchy
                entity.HasOne(e => e.Parent)
                    .WithMany(e => e.Children)
                    .HasForeignKey(e => e.ParentId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(e => e.CoverPhoto)
                    .WithMany()
                    .HasForeignKey(e => e.CoverPhotoId)
                    .OnDelete(DeleteBehavior.SetNull);
            });

            // Configure PhotoFavorite entity
            modelBuilder.Entity<PhotoFavorite>(entity =>
            {
                entity.HasKey(e => e.Id);

                entity.HasOne(e => e.Photo)
                    .WithMany()
                    .HasForeignKey(e => e.PhotoId)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(e => e.User)
                    .WithMany()
                    .HasForeignKey(e => e.UserId)
                    .OnDelete(DeleteBehavior.Cascade);

                // Ensure a user can only favorite a photo once
                entity.HasIndex(e => new { e.PhotoId, e.UserId }).IsUnique();
            });

            modelBuilder.Entity<PhotoCollection>(entity =>
            {
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Name)
                    .IsRequired()
                    .HasMaxLength(100);

                entity.HasOne(e => e.Gallery)
                    .WithMany()
                    .HasForeignKey(e => e.GalleryId)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(e => e.User)
                    .WithMany()
                    .HasForeignKey(e => e.UserId)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasIndex(e => new { e.GalleryId, e.UserId, e.Name }).IsUnique();
            });

            modelBuilder.Entity<PhotoCollectionPhoto>(entity =>
            {
                entity.HasKey(e => e.Id);

                entity.HasOne(e => e.PhotoCollection)
                    .WithMany(c => c.Photos)
                    .HasForeignKey(e => e.PhotoCollectionId)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(e => e.Photo)
                    .WithMany()
                    .HasForeignKey(e => e.PhotoId)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasIndex(e => new { e.PhotoCollectionId, e.PhotoId }).IsUnique();
            });
        }
    }
}
