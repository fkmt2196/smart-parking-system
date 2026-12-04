using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using SmartParking.Domain.Entities;

namespace SmartParking.Application.Common.Interfaces;

public interface IApplicationDbContext
{
    DbSet<User> Users { get; }
    DbSet<Role> Roles { get; }
    DbSet<UserToken> UserTokens { get; }
    DbSet<RefreshToken> RefreshTokens { get; }
    DbSet<ParkingLot> ParkingLots { get; }
    DbSet<ParkingFloor> ParkingFloors { get; }
    DbSet<ParkingSlot> ParkingSlots { get; }
    DbSet<Vehicle> Vehicles { get; }
    DbSet<VehicleRegistrationBlock> VehicleRegistrationBlocks { get; }
    DbSet<ParkingSession> ParkingSessions { get; }
    DbSet<ParkingDispatch> ParkingDispatches { get; }
    DbSet<StaffLotAssignment> StaffLotAssignments { get; }
    DbSet<Booking> Bookings { get; }
    DbSet<AuditLog> AuditLogs { get; }
    DbSet<StoredImage> StoredImages { get; }
    DbSet<StaffVehicleEntry> StaffVehicleEntries { get; }
    DbSet<ParkingZone> ParkingZones { get; }
    DbSet<ParkingPolicy> ParkingPolicies { get; }
    DbSet<ParkingTicket> ParkingTickets { get; }
    DbSet<SubscriptionPlan> SubscriptionPlans { get; }
    DbSet<ParkingPass> ParkingPasses { get; }
    DbSet<SubscriptionPaymentIntent> SubscriptionPaymentIntents { get; }

    DatabaseFacade Database { get; }
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
    Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default);
}
