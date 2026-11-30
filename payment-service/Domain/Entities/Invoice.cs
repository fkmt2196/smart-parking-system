using System;
using System.Collections.Generic;

namespace Domain.Entities
{
    public class Invoice
    {
        public Guid Id { get; set; }
        public Guid? SessionId { get; set; } // Local billing session ID; null for Core sessions and booking deposits
        public ParkingSessionBilling? Session { get; set; }
        public long? BookingId { get; set; } // Core booking id; cross-database reference, no FK
        public long? CoreSessionId { get; set; } // Core parking session id for checkout payments
        public string Purpose { get; set; } = "PARKING_SESSION";

        public decimal TotalAmount { get; set; }
        public decimal? GrossAmount { get; set; } // Full checkout fee before applying any booking deposit
        public string Status { get; set; } // "Pending", "Paid", "Cancelled"
        
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? PaidAt { get; set; }

        public required ICollection<PaymentTransaction> Transactions { get; set; }
    }
}
