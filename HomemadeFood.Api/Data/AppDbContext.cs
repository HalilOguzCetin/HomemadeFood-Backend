using HomemadeFood.Api.Entities;
using HomemadeFood.Api.Constants;
using Microsoft.EntityFrameworkCore;

namespace HomemadeFood.Api.Data
{
    public class AppDbContext : DbContext
    {
        public AppDbContext(
            DbContextOptions<AppDbContext> options)
            : base(options)
        {
        }

        public DbSet<User> Users { get; set; }

        public DbSet<DeliveryProvider> DeliveryProviders { get; set; }
        public DbSet<ServiceArea> ServiceAreas { get; set; }
        public DbSet<DeliveryProviderServiceArea> DeliveryProviderServiceAreas { get; set; }
        public DbSet<CourierProfile> CourierProfiles { get; set; }
        public DbSet<CourierServiceArea> CourierServiceAreas { get; set; }
        public DbSet<CourierAvailability> CourierAvailabilities { get; set; }
        public DbSet<DeliveryQuote> DeliveryQuotes { get; set; }
        public DbSet<Delivery> Deliveries { get; set; }
        public DbSet<DeliveryAssignment> DeliveryAssignments { get; set; }
        public DbSet<DeliveryEvent> DeliveryEvents { get; set; }

        public DbSet<VerificationChallenge>
            VerificationChallenges
        { get; set; }

        public DbSet<ProducerProfile>
            ProducerProfiles
        { get; set; }

        public DbSet<ProducerBusinessHour>
            ProducerBusinessHours
        { get; set; }

        public DbSet<ProducerComplianceProfile>
            ProducerComplianceProfiles
        { get; set; }

        public DbSet<ProducerDocument>
            ProducerDocuments
        { get; set; }

        public DbSet<ProducerInspection>
            ProducerInspections
        { get; set; }

        public DbSet<Category> Categories { get; set; }

        public DbSet<Food> Foods { get; set; }

        public DbSet<FoodAllergen>
            FoodAllergens
        { get; set; }

        public DbSet<Address> Addresses { get; set; }

        public DbSet<Order> Orders { get; set; }

        public DbSet<OrderItem> OrderItems { get; set; }

        public DbSet<Review> Reviews { get; set; }

        public DbSet<Favorite> Favorites { get; set; }

        public DbSet<Cart> Carts { get; set; }

        public DbSet<CartItem> CartItems { get; set; }

        public DbSet<RecommendationSearch>
            RecommendationSearches
        { get; set; }

        public DbSet<RecommendationCandidate>
            RecommendationCandidates
        { get; set; }

        protected override void OnModelCreating(
            ModelBuilder modelBuilder)
        {
            DeliveryModelConfiguration.Configure(modelBuilder);
            base.OnModelCreating(modelBuilder);

            // -------------------------------------------------
            // USER
            // -------------------------------------------------

            modelBuilder.Entity<User>(entity =>
            {
                entity.Property(x => x.FullName)
                    .HasMaxLength(100)
                    .IsRequired();

                entity.Property(x => x.Email)
                    .HasMaxLength(255)
                    .IsRequired();

                entity.HasIndex(x => x.Email)
                    .IsUnique();

                entity.Property(x => x.PasswordHash)
                    .HasMaxLength(255)
                    .IsRequired();

                entity.Property(x => x.Phone)
                    .HasMaxLength(20)
                    .IsRequired();

                entity.Property(x => x.NormalizedPhone)
                    .HasMaxLength(20);

                entity.HasIndex(x => x.NormalizedPhone)
                    .IsUnique();

                entity.Property(x => x.IsPhoneVerified)
                    .IsRequired()
                    .HasDefaultValue(false);

                entity.Property(x => x.Role)
                    .HasMaxLength(30)
                    .IsRequired();

                entity.Property(x => x.IsEmailVerified)
                    .IsRequired()
                    .HasDefaultValue(false);
                entity.Property(x => x.TokenVersion)
    .IsRequired()
    .HasDefaultValue(0);

                entity.HasOne(x => x.ProducerProfile)
                    .WithOne(x => x.User)
                    .HasForeignKey<ProducerProfile>(
                        x => x.UserId);
            });

            // -------------------------------------------------
            // VERIFICATION CHALLENGE
            // -------------------------------------------------

            modelBuilder.Entity<VerificationChallenge>(entity =>
            {
                entity.Property(x => x.Type)
                    .HasMaxLength(40)
                    .IsRequired();

                entity.Property(x => x.TargetHash)
                    .HasMaxLength(128)
                    .IsRequired();

                entity.Property(x => x.SecretHash)
                    .HasMaxLength(128)
                    .IsRequired();

                entity.HasOne(x => x.User)
                    .WithMany(x =>
                        x.VerificationChallenges)
                    .HasForeignKey(x => x.UserId)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasIndex(x => new
                {
                    x.UserId,
                    x.Type,
                    x.UsedAt
                });

                entity.HasIndex(x => x.ExpiresAt);
            });

            // -------------------------------------------------
            // PRODUCER PROFILE
            // -------------------------------------------------

            modelBuilder.Entity<ProducerProfile>(entity =>
            {
                entity.Property(x => x.BusinessName)
                    .HasMaxLength(150)
                    .IsRequired();

                entity.Property(x => x.Description)
                    .HasMaxLength(1000)
                    .IsRequired();

                entity.Property(x => x.BusinessImageUrl)
                    .HasMaxLength(500);

                entity.Property(x => x.Address)
                    .HasMaxLength(500)
                    .IsRequired();

                entity.Property(x => x.City)
                    .HasMaxLength(100)
                    .IsRequired();

                entity.Property(x => x.District)
                    .HasMaxLength(100)
                    .IsRequired();

                entity.Property(x => x.Neighborhood)
                    .HasMaxLength(120)
                    .IsRequired();

                entity.Property(x => x.Street)
                    .HasMaxLength(150)
                    .IsRequired();

                entity.Property(x => x.BuildingNo)
                    .HasMaxLength(30)
                    .IsRequired();

                entity.Property(x => x.Floor)
                    .HasMaxLength(20);

                entity.Property(x => x.ApartmentNo)
                    .HasMaxLength(20);

                entity.Property(x => x.AddressNote)
                    .HasMaxLength(300);

                entity.Property(x => x.VerificationStatus)
                    .HasMaxLength(30)
                    .IsRequired();
                entity.Property(x => x.RejectionReason)
    .HasMaxLength(500);

                entity.Property(x => x.Rating)
                    .HasPrecision(3, 2);

                entity.Property(x => x.CapacityDate)
                    .HasColumnType("date");

                entity.Property(x => x.CapacityVersion)
                    .IsConcurrencyToken()
                    .HasDefaultValue(1);

                entity.Property(x => x.AvailabilityMode)
                    .HasMaxLength(20)
                    .IsRequired()
                    .HasDefaultValue(
                        ProducerAvailabilityModes.ForceOpen);
            });

            // -------------------------------------------------
            // PRODUCER COMPLIANCE PROFILE
            // -------------------------------------------------

            modelBuilder.Entity<ProducerComplianceProfile>(entity =>
            {
                entity.HasOne(x => x.ProducerProfile)
                    .WithOne(x => x.ComplianceProfile)
                    .HasForeignKey<ProducerComplianceProfile>(
                        x => x.ProducerProfileId)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasIndex(x => x.ProducerProfileId)
                    .IsUnique();

                entity.Property(x => x.TaxStatus)
                    .HasMaxLength(40)
                    .IsRequired()
                    .HasDefaultValue(
                        ProducerTaxStatuses.NotDeclared);

                entity.Property(x => x.TaxNumber)
                    .HasMaxLength(32);

                entity.Property(x =>
                        x.TaxExemptionCertificateNumber)
                    .HasMaxLength(100);

                entity.Property(x =>
                        x.FoodBusinessRegistrationNumber)
                    .HasMaxLength(100);

                entity.Property(x => x.FoodRegistrationStatus)
                    .HasMaxLength(40)
                    .IsRequired()
                    .HasDefaultValue(
                        ProducerFoodRegistrationStatuses.NotDeclared);

                entity.Property(x => x.PaymentAccountStatus)
                    .HasMaxLength(40)
                    .IsRequired()
                    .HasDefaultValue(
                        ProducerPaymentAccountStatuses.NotConfigured);

                entity.Property(x => x.PaymentAccountReference)
                    .HasMaxLength(150);

                entity.Property(x => x.ComplianceStatus)
                    .HasMaxLength(40)
                    .IsRequired()
                    .HasDefaultValue(
                        ProducerComplianceStatuses.InfrastructureOnly);

                entity.Property(x => x.ReviewNote)
                    .HasMaxLength(1000);
            });

            // -------------------------------------------------
            // PRODUCER DOCUMENT
            // -------------------------------------------------

            modelBuilder.Entity<ProducerDocument>(entity =>
            {
                entity.HasOne(x => x.ProducerProfile)
                    .WithMany(x => x.Documents)
                    .HasForeignKey(x => x.ProducerProfileId)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.Property(x => x.DocumentType)
                    .HasMaxLength(60)
                    .IsRequired();

                entity.Property(x => x.DocumentNumber)
                    .HasMaxLength(150);

                entity.Property(x => x.StorageReference)
                    .HasMaxLength(500);

                entity.Property(x => x.OriginalFileName)
                    .HasMaxLength(255);

                entity.Property(x => x.VerificationStatus)
                    .HasMaxLength(40)
                    .IsRequired()
                    .HasDefaultValue(
                        ProducerDocumentVerificationStatuses.NotVerified);

                entity.Property(x => x.ReviewNote)
                    .HasMaxLength(1000);

                entity.HasIndex(x => new
                {
                    x.ProducerProfileId,
                    x.DocumentType,
                    x.IsActive
                });

                entity.HasIndex(x => x.VerificationStatus);
            });

            // -------------------------------------------------
            // PRODUCER INSPECTION
            // -------------------------------------------------

            modelBuilder.Entity<ProducerInspection>(entity =>
            {
                entity.HasOne(x => x.ProducerProfile)
                    .WithMany(x => x.Inspections)
                    .HasForeignKey(x => x.ProducerProfileId)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.Property(x => x.AuthorityType)
                    .HasMaxLength(60)
                    .IsRequired();

                entity.Property(x => x.InspectionType)
                    .HasMaxLength(100)
                    .IsRequired();

                entity.Property(x => x.Result)
                    .HasMaxLength(40)
                    .IsRequired()
                    .HasDefaultValue(
                        ProducerInspectionResults.Pending);

                entity.Property(x => x.Notes)
                    .HasMaxLength(2000);

                entity.Property(x => x.DocumentReference)
                    .HasMaxLength(500);

                entity.HasIndex(x => new
                {
                    x.ProducerProfileId,
                    x.InspectionDate
                });

                entity.HasIndex(x => x.Result);
            });

            // -------------------------------------------------
            // PRODUCER BUSINESS HOURS
            // -------------------------------------------------

            modelBuilder.Entity<ProducerBusinessHour>(entity =>
            {
                entity.HasOne(x => x.ProducerProfile)
                    .WithMany(x => x.BusinessHours)
                    .HasForeignKey(x => x.ProducerProfileId)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasIndex(x => new
                {
                    x.ProducerProfileId,
                    x.DayOfWeek
                })
                .IsUnique();

                entity.Property(x => x.DayOfWeek)
                    .IsRequired();

                entity.Property(x => x.IsClosed)
                    .IsRequired();

                entity.Property(x => x.OpenTime)
                    .HasColumnType("time");

                entity.Property(x => x.CloseTime)
                    .HasColumnType("time");
            });

            // -------------------------------------------------
            // CATEGORY
            // -------------------------------------------------

            modelBuilder.Entity<Category>(entity =>
            {
                entity.Property(x => x.Name)
                    .HasMaxLength(100)
                    .IsRequired();

                entity.Property(x => x.Description)
                    .HasMaxLength(500)
                    .IsRequired();
            });

            // -------------------------------------------------
            // FOOD
            // -------------------------------------------------

            modelBuilder.Entity<Food>(entity =>
            {
                entity.Property(x => x.Name)
                    .HasMaxLength(100)
                    .IsRequired();

                entity.Property(x => x.Description)
                    .HasMaxLength(1000)
                    .IsRequired();

                entity.Property(x => x.Ingredients)
                    .HasMaxLength(2000)
                    .IsRequired()
                    .HasDefaultValue(string.Empty);

                entity.Property(x => x.ImageUrl)
                    .HasMaxLength(500)
                    .IsRequired();

                entity.Property(x => x.Price)
                    .HasPrecision(18, 2);

                entity.Property(x => x.UnitType)
                    .HasMaxLength(20)
                    .IsRequired()
                    .HasDefaultValue(
                        FoodUnitTypes.Portion);

                entity.Property(x => x.DailyCapacity)
                    .IsRequired()
                    .HasDefaultValue(1);

                entity.Property(x =>
                        x.MinimumOrderLeadTimeMinutes)
                    .IsRequired()
                    .HasDefaultValue(0);
            });

            // -------------------------------------------------
            // FOOD ALLERGEN
            // -------------------------------------------------

            modelBuilder.Entity<FoodAllergen>(entity =>
            {
                entity.HasKey(x => new
                {
                    x.FoodId,
                    x.AllergenCode
                });

                entity.Property(x => x.AllergenCode)
                    .HasMaxLength(40)
                    .IsRequired();

                entity.HasOne(x => x.Food)
                    .WithMany(x => x.Allergens)
                    .HasForeignKey(x => x.FoodId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            // -------------------------------------------------
            // ADDRESS
            // -------------------------------------------------

            modelBuilder.Entity<Address>(entity =>
            {
                entity.Property(x => x.Title)
                    .HasMaxLength(50)
                    .IsRequired();

                entity.Property(x => x.FullAddress)
                    .HasMaxLength(500)
                    .IsRequired();
                entity.Property(a => a.City)
    .IsRequired()
    .HasMaxLength(100);

                entity.Property(a => a.District)
                    .IsRequired()
                    .HasMaxLength(100);

                entity.Property(a => a.Neighborhood)
                    .IsRequired()
                    .HasMaxLength(120);

                entity.Property(a => a.Street)
                    .IsRequired()
                    .HasMaxLength(150);

                entity.Property(a => a.BuildingNo)
                    .IsRequired()
                    .HasMaxLength(30);

                entity.Property(a => a.Floor)
                    .HasMaxLength(20);

                entity.Property(a => a.ApartmentNo)
                    .HasMaxLength(20);

                entity.Property(a => a.AddressNote)
                    .HasMaxLength(300);
            });

            // -------------------------------------------------
            // CART
            // -------------------------------------------------

            modelBuilder.Entity<Cart>(entity =>
            {
                entity.HasOne(x => x.User)
                    .WithOne(x => x.Cart)
                    .HasForeignKey<Cart>(
                        x => x.UserId)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(x => x.ProducerProfile)
                    .WithMany(x => x.Carts)
                    .HasForeignKey(
                        x => x.ProducerProfileId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(x =>
                        x.RecommendationSearch)
                    .WithMany()
                    .HasForeignKey(x =>
                        x.RecommendationSearchId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasIndex(x =>
                    x.RecommendationSearchId);
            });

            // -------------------------------------------------
            // CART ITEM
            // -------------------------------------------------

            modelBuilder.Entity<CartItem>(entity =>
            {
                entity.Property(x => x.UnitTypeSnapshot)
                    .HasMaxLength(20)
                    .IsRequired()
                    .HasDefaultValue(
                        FoodUnitTypes.Portion);

                entity.HasOne(x => x.Cart)
                    .WithMany(x => x.Items)
                    .HasForeignKey(x => x.CartId)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(x => x.Food)
                    .WithMany(x => x.CartItems)
                    .HasForeignKey(x => x.FoodId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasIndex(x => new
                {
                    x.CartId,
                    x.FoodId
                })
                    .IsUnique();
            });

            // -------------------------------------------------
            // FAVORITE
            // -------------------------------------------------

            modelBuilder.Entity<Favorite>(entity =>
            {
                entity.HasOne(x => x.User)
                    .WithMany(x => x.Favorites)
                    .HasForeignKey(x => x.UserId)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(x => x.Food)
                    .WithMany(x => x.Favorites)
                    .HasForeignKey(x => x.FoodId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasIndex(x => new
                {
                    x.UserId,
                    x.FoodId
                })
                    .IsUnique();
            });

            // -------------------------------------------------
            // ORDER
            // -------------------------------------------------

            modelBuilder.Entity<Order>(entity =>
            {
                entity.Property(x =>
                        x.DeliveryAddressTitle)
                    .HasMaxLength(50)
                    .IsRequired();

                entity.Property(x =>
                        x.DeliveryAddress)
                    .HasMaxLength(500)
                    .IsRequired();

                entity.Property(x =>
                        x.PaymentMethod)
                    .HasMaxLength(30)
                    .IsRequired();

                entity.Property(x =>
                        x.CustomerNote)
                    .HasMaxLength(500)
                    .IsRequired();

                entity.Property(x => x.Status)
                    .HasMaxLength(30)
                    .IsRequired();

                entity.Property(x =>
                        x.StatusVersion)
                    .IsConcurrencyToken()
                    .HasDefaultValue(1);

                entity.Property(x => x.TotalPrice)
                    .HasPrecision(18, 2);

                entity.Property(x =>
                        x.SuitabilityScore)
                    .HasPrecision(5, 2);

                entity.HasOne(x => x.Customer)
                    .WithMany(x => x.Orders)
                    .HasForeignKey(x => x.CustomerId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(x =>
                        x.ProducerProfile)
                    .WithMany(x => x.Orders)
                    .HasForeignKey(x =>
                        x.ProducerProfileId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(x =>
                        x.RecommendationSearch)
                    .WithMany()
                    .HasForeignKey(x =>
                        x.RecommendationSearchId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasIndex(x =>
                        x.RecommendationSearchId)
                    .IsUnique();
            });

            // -------------------------------------------------
            // ORDER ITEM
            // -------------------------------------------------

            modelBuilder.Entity<OrderItem>(entity =>
            {
                entity.Property(x => x.FoodName)
                    .HasMaxLength(100)
                    .IsRequired();

                entity.Property(x => x.UnitTypeSnapshot)
                    .HasMaxLength(20)
                    .IsRequired()
                    .HasDefaultValue(
                        FoodUnitTypes.Portion);

                entity.Property(x => x.UnitPrice)
                    .HasPrecision(18, 2);

                entity.Property(x => x.TotalPrice)
                    .HasPrecision(18, 2);

                entity.HasOne(x => x.Order)
                    .WithMany(x => x.OrderItems)
                    .HasForeignKey(x => x.OrderId)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(x => x.Food)
                    .WithMany(x => x.OrderItems)
                    .HasForeignKey(x => x.FoodId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // -------------------------------------------------
            // REVIEW
            // -------------------------------------------------

            modelBuilder.Entity<Review>(entity =>
            {
                entity.Property(x => x.Comment)
                    .HasMaxLength(1000)
                    .IsRequired();

                entity.HasOne(x => x.Customer)
                    .WithMany(x => x.Reviews)
                    .HasForeignKey(x => x.CustomerId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(x => x.Order)
                    .WithOne(x => x.Review)
                    .HasForeignKey<Review>(
                        x => x.OrderId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(x =>
                        x.ProducerProfile)
                    .WithMany(x => x.Reviews)
                    .HasForeignKey(x =>
                        x.ProducerProfileId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // -------------------------------------------------
            // RECOMMENDATION SEARCH
            // -------------------------------------------------

            modelBuilder.Entity<RecommendationSearch>(
                entity =>
                {
                    entity.Property(x =>
                            x.SearchText)
                        .HasMaxLength(100)
                        .IsRequired();

                    entity.HasMany(x =>
                            x.Candidates)
                        .WithOne(x =>
                            x.RecommendationSearch)
                        .HasForeignKey(x =>
                            x.RecommendationSearchId)
                        .OnDelete(
                            DeleteBehavior.Cascade);
                });

            // -------------------------------------------------
            // RECOMMENDATION CANDIDATE
            // -------------------------------------------------

            modelBuilder.Entity<RecommendationCandidate>(
                entity =>
                {
                    entity.Property(x => x.FoodName)
                        .HasMaxLength(100)
                        .IsRequired();

                    entity.Property(x =>
                            x.BusinessName)
                        .HasMaxLength(150)
                        .IsRequired();

                    entity.Property(x => x.Price)
                        .HasPrecision(18, 2);

                    entity.Property(x =>
                            x.AverageRating)
                        .HasPrecision(3, 2);

                    entity.HasIndex(x => new
                    {
                        x.RecommendationSearchId,
                        x.Rank
                    });
                });
        }
    }
}
