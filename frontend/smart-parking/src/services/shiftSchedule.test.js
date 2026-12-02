import { describe, expect, it } from "vitest";
import {
  activeShiftDuty,
  canEditRoster,
  canStartShift,
  shiftTiming,
  shiftWindow,
  staffLabel,
  weekQuery,
} from "./shiftSchedule.js";

const at = (iso) => new Date(iso);

describe("shift schedule rules", () => {
  it("computes windows in Vietnam time regardless of browser timezone", () => {
    const morning = shiftWindow("2026-12-02", "MORNING");
    expect(morning.startsAt.toISOString()).toBe("2026-12-01T22:00:00.000Z");
    expect(morning.endsAt.toISOString()).toBe("2026-12-02T06:00:00.000Z");
    const night = shiftWindow("2026-12-02", "NIGHT");
    expect(night.startsAt.toISOString()).toBe("2026-12-02T14:00:00.000Z");
    expect(night.endsAt.toISOString()).toBe("2026-12-02T22:00:00.000Z");
  });

  it("returns null for unknown shift code or bad date", () => {
    expect(shiftWindow("2026-12-02", "LUNCH")).toBeNull();
    expect(shiftWindow("02/12/2026", "MORNING")).toBeNull();
    expect(shiftTiming("bad", "MORNING")).toBe("ended");
  });

  it("classifies before, running and ended around the boundaries", () => {
    // Ca sáng 02/12: 05:00-13:00 giờ VN = 22:00Z (01/12) - 06:00Z (02/12)
    expect(shiftTiming("2026-12-02", "MORNING", at("2026-12-01T21:59:59Z"))).toBe("before");
    expect(shiftTiming("2026-12-02", "MORNING", at("2026-12-01T22:00:00Z"))).toBe("running");
    expect(shiftTiming("2026-12-02", "MORNING", at("2026-12-02T05:59:59Z"))).toBe("running");
    expect(shiftTiming("2026-12-02", "MORNING", at("2026-12-02T06:00:00Z"))).toBe("ended");
  });

  it("keeps yesterday's night shift running until 05:00 the next morning", () => {
    // 03:00 sáng 02/12 giờ VN = 20:00Z (01/12): ca đêm của 01/12 vẫn chạy.
    expect(shiftTiming("2026-12-01", "NIGHT", at("2026-12-01T20:00:00Z"))).toBe("running");
    expect(shiftTiming("2026-12-01", "NIGHT", at("2026-12-01T22:00:00Z"))).toBe("ended");
  });

  it("allows editing the roster for planned or running shifts that have not ended", () => {
    const now = at("2026-12-02T03:00:00Z"); // 10:00 VN
    expect(canEditRoster(null, "2026-12-02", "AFTERNOON", now)).toBe(true);
    expect(canEditRoster({ status: "PLANNED" }, "2026-12-02", "AFTERNOON", now)).toBe(true);
    expect(canEditRoster({ status: "IN_PROGRESS" }, "2026-12-02", "MORNING", now)).toBe(true);
    expect(canEditRoster({ status: "COMPLETED" }, "2026-12-02", "AFTERNOON", now)).toBe(false);
    expect(canEditRoster({ status: "PLANNED" }, "2026-12-01", "AFTERNOON", now)).toBe(false);
  });

  it("starts a shift only when it has staff and is inside its hours", () => {
    const now = at("2026-12-02T03:00:00Z"); // 10:00 VN
    const withStaff = { status: "PLANNED", assignments: [{ staffId: 7 }] };
    expect(canStartShift(withStaff, "2026-12-02", "MORNING", now)).toBe(true);
    expect(canStartShift(withStaff, "2026-12-02", "AFTERNOON", now)).toBe(false);
    expect(canStartShift(withStaff, "2026-12-01", "AFTERNOON", now)).toBe(false);
    expect(canStartShift({ status: "PLANNED", assignments: [] }, "2026-12-02", "MORNING", now)).toBe(false);
    expect(canStartShift({ status: "IN_PROGRESS", assignments: [{}] }, "2026-12-02", "MORNING", now)).toBe(false);
    expect(canStartShift(null, "2026-12-02", "MORNING", now)).toBe(false);
  });

  it("labels staff by Operations name, then roster name, then id", () => {
    const roster = [{ userId: 8, userFullName: "Trần Thị B" }];
    expect(staffLabel({ staffId: 7, staffName: "Nguyễn Văn A" }, roster)).toBe("Nguyễn Văn A");
    expect(staffLabel({ staffId: 8 }, roster)).toBe("Trần Thị B");
    expect(staffLabel({ staffId: 9 }, roster)).toBe("Nhân viên #9");
  });

  it("builds the week query from Monday to Sunday", () => {
    expect(weekQuery(new Date(2026, 10, 30))).toBe("from=2026-11-30&to=2026-12-06");
    expect(weekQuery(new Date(2026, 11, 28))).toBe("from=2026-12-28&to=2027-01-03");
  });
});

describe("activeShiftDuty", () => {
  const mine = [
    { lotId: 2, shiftStatus: "IN_PROGRESS", status: "CLOCKED_IN", dutyCode: "SLOT_VERIFIER" },
    { lotId: 3, shiftStatus: "PLANNED", status: "ASSIGNED", dutyCode: "GATE" },
  ];
  it("returns the duty of the running shift the staff clocked into at that lot", () => {
    expect(activeShiftDuty(mine, 2)).toBe("SLOT_VERIFIER");
    expect(activeShiftDuty(mine, 3)).toBeNull();
    expect(activeShiftDuty(undefined, 2)).toBeNull();
  });
});
