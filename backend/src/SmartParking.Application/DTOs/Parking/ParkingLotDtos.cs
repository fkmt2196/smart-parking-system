using System.ComponentModel.DataAnnotations;

namespace SmartParking.Application.DTOs.Parking;

public class ParkingLotDto
{
    public int Id { get; set; }
    public string Name { get; set; } = null!;
    public string? Address { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public int TotalCapacity { get; set; }
    public int TotalFloors { get; set; }
    public int AvailableSlotsCount { get; set; }
    public int OccupiedSlotsCount { get; set; }
    public bool IsActive { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public int PhysicalSlotsCount { get; set; }
    public int ConfiguredCapacity { get; set; }
    public CreatedManagerAccountDto? ManagerAccount { get; set; }
}

public class CreatedManagerAccountDto
{
    public string Username { get; set; } = null!;
    public string Email { get; set; } = null!;
    public string InitialPassword { get; set; } = null!;
    public string FullName { get; set; } = null!;
}

public class ParkingLotDetailDto : ParkingLotDto
{
    public IReadOnlyList<ParkingFloorSummaryDto> Floors { get; set; } = [];
}

public class CreateParkingLotRequestDto
{
    [Required(ErrorMessage = "Tên bãi đỗ xe là bắt buộc.")]
    [StringLength(100, MinimumLength = 2, ErrorMessage = "Tên bãi đỗ xe phải từ 2 đến 100 ký tự.")]
    public string Name { get; set; } = null!;

    [StringLength(255, ErrorMessage = "Địa chỉ bãi đỗ xe tối đa 255 ký tự.")]
    public string? Address { get; set; }

    [Range(-90, 90, ErrorMessage = "Vĩ độ phải nằm trong khoảng -90 đến 90.")]
    public double? Latitude { get; set; }

    [Range(-180, 180, ErrorMessage = "Kinh độ phải nằm trong khoảng -180 đến 180.")]
    public double? Longitude { get; set; }

    [Range(0, 100000, ErrorMessage = "Sức chứa bãi đỗ xe phải từ 0 đến 100.000.")]
    public int TotalCapacity { get; set; } = 0;

    // Optional together: when supplied, the API provisions the complete layout in one request.
    [Range(1, 100, ErrorMessage = "Số tầng phải từ 1 đến 100.")]
    public int? FloorCount { get; set; }

    [Range(1, 26, ErrorMessage = "Số khu mỗi tầng phải từ 1 đến 26.")]
    public int? ZoneCount { get; set; }

    [Range(1, 10000, ErrorMessage = "Số chỗ mỗi khu phải từ 1 đến 10.000.")]
    public int? SlotsPerZone { get; set; }

    public bool IsActive { get; set; } = true;
}

public class UpdateParkingLotRequestDto
{
    [Required(ErrorMessage = "Tên bãi đỗ xe là bắt buộc.")]
    [StringLength(100, MinimumLength = 2, ErrorMessage = "Tên bãi đỗ xe phải từ 2 đến 100 ký tự.")]
    public string Name { get; set; } = null!;

    [StringLength(255, ErrorMessage = "Địa chỉ bãi đỗ xe tối đa 255 ký tự.")]
    public string? Address { get; set; }

    [Range(-90, 90, ErrorMessage = "Vĩ độ phải nằm trong khoảng -90 đến 90.")]
    public double? Latitude { get; set; }

    [Range(-180, 180, ErrorMessage = "Kinh độ phải nằm trong khoảng -180 đến 180.")]
    public double? Longitude { get; set; }

    [Range(0, 100000, ErrorMessage = "Sức chứa bãi đỗ xe phải từ 0 đến 100.000.")]
    public int TotalCapacity { get; set; }

    public bool IsActive { get; set; }
}

public class UpdateLotStatusRequestDto
{
    [Required(ErrorMessage = "Trạng thái hoạt động là bắt buộc.")]
    public bool IsActive { get; set; }

    [StringLength(255, ErrorMessage = "Lý do thay đổi trạng thái tối đa 255 ký tự.")]
    public string? Reason { get; set; }
}

public class ParkingLotFilterDto
{
    [Range(1, int.MaxValue, ErrorMessage = "Số trang phải lớn hơn 0.")]
    public int PageNumber { get; set; } = 1;

    [Range(1, 100, ErrorMessage = "Số lượng bản ghi mỗi trang từ 1 đến 100.")]
    public int PageSize { get; set; } = 10;

    public bool? IsActive { get; set; }

    public string? Search { get; set; }
}
