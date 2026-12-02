// Quy tắc thời gian của ca trực. Giờ ca theo giờ Việt Nam (UTC+7), khớp với Operations Service.
const VN_OFFSET_HOURS = 7;
const WINDOWS = {
  MORNING: { startHour: 5, endHour: 13, endDayOffset: 0 },
  AFTERNOON: { startHour: 13, endHour: 21, endDayOffset: 0 },
  NIGHT: { startHour: 21, endHour: 5, endDayOffset: 1 },
};

// Thời điểm tuyệt đối (Date) của một mốc giờ Việt Nam, không phụ thuộc múi giờ của trình duyệt.
const vietnamInstant = (dateStr, hour, dayOffset = 0) => {
  const [year, month, day] = dateStr.split("-").map(Number);
  return new Date(Date.UTC(year, month - 1, day + dayOffset, hour - VN_OFFSET_HOURS, 0, 0));
};

export function shiftWindow(dateStr, code) {
  const rule = WINDOWS[code];
  if (!rule || !/^\d{4}-\d{2}-\d{2}$/.test(dateStr || "")) return null;
  return {
    startsAt: vietnamInstant(dateStr, rule.startHour),
    endsAt: vietnamInstant(dateStr, rule.endHour, rule.endDayOffset),
  };
}

// before: chưa tới giờ · running: đang trong giờ ca · ended: đã hết giờ ca.
export function shiftTiming(dateStr, code, now = new Date()) {
  const window = shiftWindow(dateStr, code);
  if (!window) return "ended";
  if (now >= window.endsAt) return "ended";
  return now < window.startsAt ? "before" : "running";
}

// Ca còn được thêm/gỡ nhân viên: chưa qua giờ và (chưa tạo hoặc còn đang lên lịch).
export const canEditRoster = (shift, dateStr, code, now = new Date()) =>
  shiftTiming(dateStr, code, now) !== "ended" && (!shift || ["PLANNED", "IN_PROGRESS"].includes(shift.status));

// Chỉ bắt đầu ca khi đã có Staff và đang trong giờ ca.
export const canStartShift = (shift, dateStr, code, now = new Date()) =>
  Boolean(shift) && shift.status === "PLANNED" && (shift.assignments?.length ?? 0) > 0 && shiftTiming(dateStr, code, now) === "running";

export const DUTY_LABELS = {
  GATE: "Trực cổng",
  SLOT_VERIFIER: "Trực khu vực",
  BOTH: "Cổng & khu vực",
};
export const DUTY_SHORT = { GATE: "Cổng", SLOT_VERIFIER: "Khu vực", BOTH: "Cổng & khu vực" };

// Ưu tiên tên Operations trả về, sau đó tên trong danh sách Staff của bãi, cuối cùng mới hiện mã.
export function staffLabel(assignment, staffList = []) {
  if (assignment.staffName) return assignment.staffName;
  const found = staffList.find((person) => Number(person.userId) === Number(assignment.staffId));
  return found?.userFullName || `Nhân viên #${assignment.staffId}`;
}

const pad = (value) => String(value).padStart(2, "0");
export const dateKey = (date) => `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`;

// Query lấy lịch của đúng tuần đang xem.
export function weekQuery(monday) {
  const sunday = new Date(monday);
  sunday.setDate(sunday.getDate() + 6);
  return `from=${dateKey(monday)}&to=${dateKey(sunday)}`;
}

export const SHIFT_LABELS = { MORNING: "Ca sáng", AFTERNOON: "Ca chiều", NIGHT: "Ca đêm" };
export const ASSIGNMENT_STATUS_LABELS = {
  ASSIGNED: "Chưa vào ca",
  CLOCKED_IN: "Đang làm việc",
  PENDING_RECONCILIATION: "Chờ đối soát",
  VERIFIED: "Đã đối soát",
};

// Staff chỉ Clock-in khi Manager đã bắt đầu ca và ca chưa hết giờ.
export const canClockIn = (shift, now = new Date()) =>
  shift.status === "ASSIGNED" && shift.shiftStatus === "IN_PROGRESS" && shiftTiming(shift.businessDate, shift.shiftCode, now) !== "ended";

export const canClockOut = (shift) => shift.status === "CLOCKED_IN";

// Chuyển chuỗi người dùng nhập thành số tiền không âm; chuỗi rỗng nghĩa là không nhập.
export function parseCash(text) {
  const value = String(text ?? "").trim().replace(/[.,\s]/g, "");
  if (value === "") return { ok: true, amount: null };
  if (!/^\d{1,12}$/.test(value)) return { ok: false, amount: null };
  return { ok: true, amount: Number(value) };
}

// Nhiệm vụ Staff đang đảm nhận tại bãi: lấy từ ca đang chạy mà Staff đã Clock-in,
// không lấy từ phân công bãi cố định (phân công đó chỉ cho biết Staff thuộc bãi nào).
export const activeShiftDuty = (myShifts, lotId) =>
  (myShifts || []).find(
    (s) => String(s.lotId) === String(lotId) && s.shiftStatus === "IN_PROGRESS" && s.status === "CLOCKED_IN",
  )?.dutyCode ?? null;

// Thứ Hai (giờ máy) của tuần chứa ngày `date`.
export function mondayOf(date) {
  const result = new Date(date.getFullYear(), date.getMonth(), date.getDate());
  result.setDate(result.getDate() - ((result.getDay() + 6) % 7));
  return result;
}

export const addDays = (date, count) => {
  const result = new Date(date);
  result.setDate(result.getDate() + count);
  return result;
};
