import { useEffect, useMemo, useState } from "react";
import { apiRequest } from "../services/api.js";
import { operationsRequest } from "../services/operationsApi.js";
import { Feedback, itemsOf } from "../components/WorkspaceUI.jsx";
import {
  DUTY_LABELS,
  DUTY_SHORT,
  canEditRoster,
  canStartShift,
  shiftTiming,
  staffLabel,
  weekQuery,
} from "../services/shiftSchedule.js";
import "../operations.css";

const SHIFT_CONFIGS = [
  { code: "MORNING", label: "Ca sáng", time: "05:00 – 13:00", icon: "S" },
  { code: "AFTERNOON", label: "Ca chiều", time: "13:00 – 21:00", icon: "C" },
  { code: "NIGHT", label: "Ca đêm", time: "21:00 – 05:00", icon: "Đ" },
];

function toDateString(d) {
  const year = d.getFullYear();
  const month = String(d.getMonth() + 1).padStart(2, "0");
  const day = String(d.getDate()).padStart(2, "0");
  return `${year}-${month}-${day}`;
}

function getMonday(date) {
  const d = new Date(date);
  const day = d.getDay();
  const diff = d.getDate() - day + (day === 0 ? -6 : 1);
  return new Date(d.setDate(diff));
}

function getWeeksInMonth(year, month) {
  const weeks = [];
  const firstDay = new Date(year, month - 1, 1);
  const lastDay = new Date(year, month, 0);

  let currentMonday = getMonday(firstDay);
  let weekNum = 1;

  while (currentMonday <= lastDay || (currentMonday.getMonth() === month - 1)) {
    const sunday = new Date(currentMonday);
    sunday.setDate(sunday.getDate() + 6);

    const label = `Tuần ${weekNum} (${currentMonday.getDate()}/${currentMonday.getMonth() + 1} – ${sunday.getDate()}/${sunday.getMonth() + 1})`;
    weeks.push({
      weekNum,
      monday: new Date(currentMonday),
      label,
    });

    currentMonday.setDate(currentMonday.getDate() + 7);
    weekNum++;
    if (weekNum > 6) break;
  }
  return weeks;
}

export default function ShiftManagement() {
  const [lots, setLots] = useState([]);
  const [lotId, setLotId] = useState("");
  const [staff, setStaff] = useState([]);
  const [records, setRecords] = useState([]);
  const [loading, setLoading] = useState(true);
  const [busy, setBusy] = useState(false);
  const [removeTarget, setRemoveTarget] = useState(null);
  const [error, setError] = useState("");
  const [notice, setNotice] = useState("");
  const [revision, setRevision] = useState(0);

  // Bộ lọc Thời gian: Năm, Tháng, Tuần
  const today = useMemo(() => new Date(), []);
  // Đồng hồ cập nhật mỗi phút để ca tự chuyển trạng thái (hết giờ, tới giờ bắt đầu).
  const [now, setNow] = useState(() => new Date());
  useEffect(() => {
    const timer = setInterval(() => setNow(new Date()), 60_000);
    return () => clearInterval(timer);
  }, []);
  const [currentYear, setCurrentYear] = useState(today.getFullYear());
  const [currentMonth, setCurrentMonth] = useState(today.getMonth() + 1);
  const [selectedMonday, setSelectedMonday] = useState(() => getMonday(today));

  // Modal phân công
  const [activeModal, setActiveModal] = useState(null); // { dateStr, config, shift }
  const modalKey = `${activeModal?.dateStr ?? ""}-${activeModal?.config?.code ?? ""}`;
  useEffect(() => setRemoveTarget(null), [modalKey]);
  const [selectedStaffId, setSelectedStaffId] = useState("");
  const [selectedDuty, setSelectedDuty] = useState("GATE");
  const [assignNote, setAssignNote] = useState("");

  // Load danh sách bãi xe
  useEffect(() => {
    let active = true;
    apiRequest("/v1/staff-assignments/my-lots")
      .then((result) => {
        if (!active) return;
        const values = itemsOf(result?.data);
        setLots(values);
        setLotId((current) => current || String(values[0]?.lotId || ""));
      })
      .catch((e) => { if (active) setError(e.message); })
      .finally(() => { if (active) setLoading(false); });
    return () => { active = false; };
  }, []);

  // Load ca trực từ Operations Service (+ fallback danh sách nhân viên từ Core API)
  useEffect(() => {
    if (!lotId) return;
    let active = true;
    setError("");
    operationsRequest(`/shifts/workspace?lotId=${lotId}&${weekQuery(selectedMonday)}`)
      .then((result) => {
        if (!active) return;
        setRecords(itemsOf(result?.data?.shifts));
        setStaff(itemsOf(result?.data?.staff));
      })
      .catch(async (e) => {
        if (!active) return;
        setError(e.message);
        try {
          const coreStaff = await apiRequest(`/v1/staff-assignments?LotId=${lotId}&IsActive=true&Page=1&PageSize=100`);
          if (!active) return;
          const unique = new Map();
          for (const item of itemsOf(coreStaff?.data)) {
            if (item?.userRole === "STAFF" && item?.userId && !unique.has(item.userId)) {
              unique.set(item.userId, { userId: item.userId, userFullName: item.userFullName || "" });
            }
          }
          setStaff(Array.from(unique.values()));
        } catch {
          // Giữ lỗi chính từ Operations Service
        }
      });
    return () => { active = false; };
  }, [lotId, revision, selectedMonday]);

  // Tính 7 ngày trong tuần từ selectedMonday
  const weekDays = useMemo(() => {
    const days = [];
    const dayNames = ["Thứ 2", "Thứ 3", "Thứ 4", "Thứ 5", "Thứ 6", "Thứ 7", "Chủ nhật"];
    for (let i = 0; i < 7; i++) {
      const d = new Date(selectedMonday);
      d.setDate(d.getDate() + i);
      days.push({
        name: dayNames[i],
        date: d,
        dateStr: toDateString(d),
        isToday: toDateString(d) === toDateString(today),
      });
    }
    return days;
  }, [selectedMonday, today]);

  // Danh sách tuần trong tháng đã chọn
  const weeksList = useMemo(() => {
    return getWeeksInMonth(currentYear, currentMonth);
  }, [currentYear, currentMonth]);

  // Khi chọn dropdown Tuần
  function handleWeekChange(monday) {
    setSelectedMonday(new Date(monday));
    setCurrentYear(monday.getFullYear());
    setCurrentMonth(monday.getMonth() + 1);
  }

  // Điều hướng tuần trước / sau
  function changeWeek(deltaWeeks) {
    const nextMonday = new Date(selectedMonday);
    nextMonday.setDate(nextMonday.getDate() + deltaWeeks * 7);
    setSelectedMonday(nextMonday);
    setCurrentYear(nextMonday.getFullYear());
    setCurrentMonth(nextMonday.getMonth() + 1);
  }

  function goToToday() {
    const mon = getMonday(today);
    setSelectedMonday(mon);
    setCurrentYear(today.getFullYear());
    setCurrentMonth(today.getMonth() + 1);
  }

  // Map ca trực theo key: `${dateStr}_${code}`
  const shiftMap = useMemo(() => {
    const map = new Map();
    records.forEach((s) => {
      map.set(`${s.businessDate}_${s.code}`, s);
    });
    return map;
  }, [records]);

  // Tính màu sắc ca:
  // - Ngày đã qua (< 17/11): 🔴 Màu đỏ (dù có hay chưa phân công)
  // - Từ hôm nay trở đi (>= 17/11): 🟢 Xanh lá cây nếu Ca trống | 🟡 Vàng nếu đã phân công (chưa tới giờ / đang trực)
  function getShiftStatusStyle(shift, dateStr, code) {
    const assignments = shift?.assignments || [];
    const hasAssignments = assignments.length > 0;
    const timing = shiftTiming(dateStr, code, now);

    // Ca quá giờ mà Manager chưa chốt: vẫn hiện để còn xử lý.
    if (timing === "ended" && shift?.status === "IN_PROGRESS") {
      return { type: "upcoming", className: "shift-slot--upcoming", badge: "Hết giờ, chưa chốt" };
    }
    // 1. Ca đã hết giờ (so theo giờ kết thúc thật, kể cả ca đêm qua ngày): đánh dấu đã qua
    if (timing === "ended") {
      return {
        type: "ended",
        className: "shift-slot--ended",
        badge: shift?.status === "COMPLETED" ? "Đã chốt" : hasAssignments ? "Đã kết thúc" : "Đã qua (Trống)",
      };
    }

    // 2. Từ hôm nay trở đi: Chưa phân công -> 🟢 Màu xanh lá cây
    if (!hasAssignments) {
      return {
        type: "empty",
        className: "shift-slot--empty",
        badge: "Ca trống",
      };
    }

    // Ca hôm nay nếu đã bấm chốt hoàn thành:
    if (shift?.status === "COMPLETED") {
      return {
        type: "ended",
        className: "shift-slot--ended",
        badge: "Đã chốt",
      };
    }

    // 3. Đã phân công và chưa tới giờ làm việc / đang trực -> 🟡 Màu vàng
    return {
      type: "upcoming",
      className: "shift-slot--upcoming",
      badge: shift?.status === "IN_PROGRESS" ? "Đang trực" : "Sắp tới",
    };
  }

  // Mở popup phân công cho ô ca
  function openSlotModal(dateStr, config) {
    const shift = shiftMap.get(`${dateStr}_${config.code}`) || null;
    setActiveModal({ dateStr, config, shift });
    setSelectedStaffId("");
    setSelectedDuty("GATE");
    setAssignNote("");
  }

  // Đồng bộ lại modal khi records cập nhật
  useEffect(() => {
    if (!activeModal) return;
    const shift = shiftMap.get(`${activeModal.dateStr}_${activeModal.config.code}`) || null;
    setActiveModal((prev) => (prev ? { ...prev, shift } : null));
  }, [shiftMap]);

  // Thực hiện phân công nhân viên
  async function handleAssignStaff(e) {
    e.preventDefault();
    if (!selectedStaffId || !assignNote.trim() || !activeModal || !lotId) return;

    setBusy(true);
    setError("");
    setNotice("");

    let createdShiftId = null;
    try {
      let shiftId = activeModal.shift?.id;

      // Nếu ca chưa có trong state (hoặc vừa được tạo ở phiên khác), tạo ca; gặp 409 thì lấy lại ca đang có.
      if (!shiftId) {
        try {
          const createRes = await operationsRequest("/shifts", {
            method: "POST",
            body: JSON.stringify({
              lotId: Number(lotId),
              businessDate: activeModal.dateStr,
              shiftCode: activeModal.config.code,
            }),
          });
          shiftId = createRes?.data?.id;
          createdShiftId = shiftId;
        } catch (createErr) {
          if (createErr?.status !== 409) throw createErr;
          const ws = await operationsRequest(
            `/shifts/workspace?lotId=${lotId}&from=${activeModal.dateStr}&to=${activeModal.dateStr}`
          );
          const existing = itemsOf(ws?.data?.shifts).find(
            (s) => s.businessDate === activeModal.dateStr && s.code === activeModal.config.code
          );
          shiftId = existing?.id;
          if (!shiftId) throw createErr;
          createdShiftId = shiftId;
        }
      }

      if (!shiftId) throw new Error("Không thể khởi tạo ca trực.");

      // Thêm nhân viên vào ca
      await operationsRequest(`/shifts/${shiftId}/assignments`, {
        method: "POST",
        body: JSON.stringify({
          staffId: Number(selectedStaffId),
          dutyCode: selectedDuty,
          note: assignNote.trim(),
        }),
      });

      setNotice(`Đã phân công nhân viên vào ${activeModal.config.label} thành công.`);
      setSelectedStaffId("");
      setAssignNote("");
      setRevision((n) => n + 1);
    } catch (err) {
      if (createdShiftId) setRevision((n) => n + 1);
      setError(err.message || "Không thể phân công ca trực.");
    } finally {
      setBusy(false);
    }
  }

  // Gỡ nhân viên khỏi ca. Ca đang chạy hoặc người đã Clock-in phải có lý do.
  async function handleRemoveStaff(staffId, reason) {
    if (!activeModal?.shift?.id) return;
    setBusy(true);
    setError("");
    setNotice("");
    try {
      const query = reason ? `?reason=${encodeURIComponent(reason)}` : "";
      await operationsRequest(`/shifts/${activeModal.shift.id}/assignments/${staffId}${query}`, { method: "DELETE" });
      setRemoveTarget(null);
      setNotice("Đã gỡ nhân viên khỏi ca.");
      setRevision((n) => n + 1);
    } catch (err) {
      setError(err.message || "Không thể gỡ nhân viên khỏi ca.");
    } finally {
      setBusy(false);
    }
  }

  // Bắt đầu / Chốt ca
  async function handleShiftAction(action) {
    if (!activeModal?.shift?.id) return;
    setBusy(true);
    setError("");
    setNotice("");
    try {
      await operationsRequest(`/shifts/${activeModal.shift.id}/${action}`, { method: "POST" });
      setNotice(action === "start" ? "Đã bắt đầu ca trực." : "Đã chốt ca trực thành công.");
      setRevision((n) => n + 1);
    } catch (err) {
      setError(err.message);
    } finally {
      setBusy(false);
    }
  }

  const modalCode = activeModal?.config.code;
  const modalTiming = activeModal ? shiftTiming(activeModal.dateStr, modalCode, now) : null;
  const rosterEditable = activeModal ? canEditRoster(activeModal.shift, activeModal.dateStr, modalCode, now) : false;
  const startable = activeModal ? canStartShift(activeModal.shift, activeModal.dateStr, modalCode, now) : false;

  return (
    <div className="ops-page-container">
      {/* THANH FILTER / TOOLBAR NHỎ GỌN TRÊN CÙNG (Không có header to) */}
      <div className="ops-toolbar">
        <div className="ops-toolbar__filters">
          <div className="ops-toolbar__item">
            <span>Bãi:</span>
            <select
              value={lotId}
              disabled={loading || busy}
              onChange={(e) => setLotId(e.target.value)}
            >
              {lots.map((l) => (
                <option key={l.lotId} value={l.lotId}>
                  {l.lotName}
                </option>
              ))}
            </select>
          </div>

          <div className="ops-toolbar__item">
            <span>Năm:</span>
            <select
              value={currentYear}
              disabled={loading || busy}
              onChange={(e) => {
                const y = Number(e.target.value);
                setCurrentYear(y);
                const firstMon = getMonday(new Date(y, currentMonth - 1, 1));
                setSelectedMonday(firstMon);
              }}
            >
              {[2025, 2026, 2027].map((y) => (
                <option key={y} value={y}>
                  Năm {y}
                </option>
              ))}
            </select>
          </div>

          <div className="ops-toolbar__item">
            <span>Tháng:</span>
            <select
              value={currentMonth}
              disabled={loading || busy}
              onChange={(e) => {
                const m = Number(e.target.value);
                setCurrentMonth(m);
                const firstMon = getMonday(new Date(currentYear, m - 1, 1));
                setSelectedMonday(firstMon);
              }}
            >
              {Array.from({ length: 12 }, (_, i) => i + 1).map((m) => (
                <option key={m} value={m}>
                  Tháng {m}
                </option>
              ))}
            </select>
          </div>

          <div className="ops-toolbar__item">
            <span>Tuần:</span>
            <select
              value={weeksList.findIndex(
                (w) => toDateString(w.monday) === toDateString(selectedMonday)
              )}
              disabled={loading || busy}
              onChange={(e) => {
                const idx = Number(e.target.value);
                if (weeksList[idx]) handleWeekChange(weeksList[idx].monday);
              }}
            >
              {weeksList.map((w, idx) => (
                <option key={idx} value={idx}>
                  {w.label}
                </option>
              ))}
            </select>
          </div>

          <button
            type="button"
            className="ops-btn-sm ops-btn-sm--outline"
            onClick={() => changeWeek(-1)}
            title="Tuần trước"
          >
            ◀
          </button>
          <button
            type="button"
            className="ops-btn-sm ops-btn-sm--outline"
            onClick={goToToday}
          >
            Hôm nay
          </button>
          <button
            type="button"
            className="ops-btn-sm ops-btn-sm--outline"
            onClick={() => changeWeek(1)}
            title="Tuần sau"
          >
            ▶
          </button>
        </div>

        <div className="ops-toolbar__actions">
          {/* Chú thích màu sắc */}
          <div className="shift-legend">
            <div className="shift-legend__item">
              <span className="shift-legend__dot shift-legend__dot--empty"></span>
              <span>Ca trống</span>
            </div>
            <div className="shift-legend__item">
              <span className="shift-legend__dot shift-legend__dot--upcoming"></span>
              <span>Chưa làm / Tương lai</span>
            </div>
            <div className="shift-legend__item">
              <span className="shift-legend__dot shift-legend__dot--ended"></span>
              <span>Đã kết thúc</span>
            </div>
          </div>

          <button
            type="button"
            className="ops-btn-sm ops-btn-sm--outline"
            disabled={busy || loading}
            onClick={() => setRevision((n) => n + 1)}
          >
            Làm mới
          </button>
        </div>
      </div>

      <Feedback loading={loading} error={error} message={notice} />

      {/* BẢNG TIMETABLE 1 TUẦN */}
      <div className="timetable-wrapper">
        <table className="timetable-grid">
          <thead>
            <tr>
              <th className="shift-header-col">Khung ca</th>
              {weekDays.map((d) => (
                <th key={d.dateStr} className={d.isToday ? "is-today" : ""}>
                  <div>{d.name}</div>
                  <small style={{ fontWeight: "normal", color: "#64748b" }}>
                    {d.date.getDate()}/{d.date.getMonth() + 1}
                  </small>
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {SHIFT_CONFIGS.map((cfg) => (
              <tr key={cfg.code}>
                <td className="shift-header-col">
                  <div style={{ fontSize: "14px" }}>{cfg.icon}</div>
                  <strong>{cfg.label}</strong>
                  <div style={{ fontSize: "11px", color: "#64748b" }}>{cfg.time}</div>
                </td>
                {weekDays.map((d) => {
                  const shift = shiftMap.get(`${d.dateStr}_${cfg.code}`);
                  const statusInfo = getShiftStatusStyle(shift, d.dateStr, cfg.code);
                  const assignments = shift?.assignments || [];

                  return (
                    <td key={d.dateStr}>
                      <div
                        className={`shift-slot ${statusInfo.className}`}
                        onClick={() => openSlotModal(d.dateStr, cfg)}
                        title="Bấm để xem và phân công nhân viên"
                      >
                        <div className="shift-slot__top">
                          <span>{cfg.label}</span>
                          <span className="shift-slot__badge">{statusInfo.badge}</span>
                        </div>

                        <div className="shift-slot__roster">
                          {assignments.length === 0 ? (
                            <span style={{ fontStyle: "italic", opacity: 0.8 }}>
                              + Bấm để phân công
                            </span>
                          ) : (
                            assignments.slice(0, 2).map((a) => (
                              <div key={a.id} className="shift-slot__person">
                                <span>👤 {staffLabel(a, staff)}</span>
                                <span className="shift-slot__person-role">
                                  ({DUTY_SHORT[a.dutyCode] || a.dutyCode})
                                </span>
                              </div>
                            ))
                          )}
                          {assignments.length > 2 && (
                            <div style={{ fontSize: "10px", fontWeight: "bold" }}>
                              +{assignments.length - 2} nhân viên khác
                            </div>
                          )}
                        </div>

                        <div className="shift-slot__bottom">
                          {assignments.length > 0
                            ? `${assignments.length} nhân viên`
                            : "Trống"}
                        </div>
                      </div>
                    </td>
                  );
                })}
              </tr>
            ))}
          </tbody>
        </table>
      </div>

      {/* POPUP / MODAL PHÂN CÔNG CA TRỰC KHI CLICK VÀO Ô */}
      {activeModal && (
        <div
          className="ops-modal-backdrop"
          onMouseDown={(e) => {
            if (e.target === e.currentTarget) setActiveModal(null);
          }}
        >
          <div className="ops-modal">
            <div className="ops-modal__head">
              <div>
                <h3>
                  {activeModal.config.icon} {activeModal.config.label} · Ngày{" "}
                  {activeModal.dateStr}
                </h3>
                <small style={{ color: "#64748b" }}>
                  Giờ làm việc: {activeModal.config.time} · Trạng thái:{" "}
                  <strong>
                    {activeModal.shift?.status === "COMPLETED"
                      ? "Đã kết thúc"
                      : activeModal.shift?.status === "IN_PROGRESS"
                      ? "Đang trực"
                      : "Lên lịch"}
                  </strong>
                </small>
              </div>
              <button
                type="button"
                className="ops-modal__close"
                onClick={() => setActiveModal(null)}
              >
                ✕
              </button>
            </div>

            <div className="ops-modal__body">
              {/* Danh sách nhân viên hiện tại trong ca */}
              <div>
                <h4 style={{ margin: "0 0 8px", fontSize: "13px", color: "#334155" }}>
                  Danh sách nhân viên trực ca ({activeModal.shift?.assignments?.length || 0}):
                </h4>
                {removeTarget && (
                  <div className="workspace-note" style={{ display: "grid", gap: "8px", margin: 0 }}>
                    <label style={{ display: "grid", gap: "4px" }}>
                      <span>Lý do gỡ {removeTarget.name} khỏi ca</span>
                      <input
                        type="text"
                        maxLength={500}
                        value={removeTarget.reason}
                        placeholder="Ví dụ: nghỉ ốm, có việc đột xuất"
                        onChange={(e) => setRemoveTarget({ ...removeTarget, reason: e.target.value })}
                      />
                    </label>
                    <div style={{ display: "flex", gap: "8px" }}>
                      <button
                        type="button"
                        className="ops-btn-sm"
                        disabled={busy || removeTarget.reason.trim().length < 3}
                        onClick={() => handleRemoveStaff(removeTarget.staffId, removeTarget.reason.trim())}
                      >
                        Xác nhận gỡ
                      </button>
                      <button type="button" className="ops-btn-sm ops-btn-sm--outline" disabled={busy} onClick={() => setRemoveTarget(null)}>
                        Hủy
                      </button>
                    </div>
                  </div>
                )}
                {(!activeModal.shift?.assignments ||
                  activeModal.shift.assignments.length === 0) && (
                  <p className="workspace-note" style={{ margin: 0 }}>
                    Ca này hiện chưa có nhân viên trực. Hãy phân công bên dưới.
                  </p>
                )}
                {activeModal.shift?.assignments?.length > 0 && (
                  <div style={{ display: "grid", gap: "6px" }}>
                    {activeModal.shift.assignments.map((a) => (
                      <div
                        key={a.id}
                        className="theme-inline-surface"
                        style={{
                          display: "flex",
                          alignItems: "center",
                          justifyContent: "space-between",
                          padding: "8px 12px",
                          background: "#f8fafc",
                          borderRadius: "6px",
                          border: "1px solid #e2e8f0",
                          fontSize: "13px",
                        }}
                      >
                        <div>
                          <strong>{staffLabel(a, staff)}</strong>
                          <span style={{ color: "#64748b", marginLeft: "8px" }}>
                            {DUTY_LABELS[a.dutyCode] || a.dutyCode}
                          </span>
                          {a.note && (
                            <small style={{ display: "block", color: "#475569", marginTop: "2px" }}>
                              Ghi chú: {a.note}
                            </small>
                          )}
                          {a.clockInAtUtc && (
                            <small style={{ display: "block", color: "#64748b" }}>
                              Vào ca {new Date(a.clockInAtUtc).toLocaleTimeString("vi-VN", { hour: "2-digit", minute: "2-digit" })}
                              {a.clockOutAtUtc && ` · Ra ca ${new Date(a.clockOutAtUtc).toLocaleTimeString("vi-VN", { hour: "2-digit", minute: "2-digit" })}`}
                              {a.handoverCashAmount != null && ` · Bàn giao ${new Intl.NumberFormat("vi-VN").format(a.handoverCashAmount)} đ`}
                            </small>
                          )}
                        </div>
                        {rosterEditable && ["ASSIGNED", "CLOCKED_IN", undefined].includes(a.status) ? (
                          <button
                            type="button"
                            className="ops-btn-sm ops-btn-sm--outline"
                            disabled={busy}
                            aria-label={`Gỡ ${staffLabel(a, staff)} khỏi ca`}
                            onClick={() => (activeModal.shift?.status === "IN_PROGRESS" || a.status === "CLOCKED_IN"
                              ? setRemoveTarget({ staffId: a.staffId, name: staffLabel(a, staff), reason: "" })
                              : handleRemoveStaff(a.staffId))}
                          >
                            Gỡ
                          </button>
                        ) : (
                          <span className="ops-badge ops-badge--success">
                            {activeModal.shift?.status === "IN_PROGRESS" ? "Đang trực" : activeModal.shift?.status === "COMPLETED" ? "Đã trực" : "Đã xếp"}
                          </span>
                        )}
                      </div>
                    ))}
                  </div>
                )}
              </div>

              {!rosterEditable && (
                <p className="workspace-note" style={{ margin: 0 }}>
                  {modalTiming === "ended"
                    ? "Ca này đã kết thúc, chỉ xem thông tin."
                    : "Ca đã chốt, không thể thay đổi danh sách nhân viên."}
                </p>
              )}

              {/* Form thêm nhân viên vào ca */}
              {rosterEditable && <form
                className="theme-inline-surface"
                onSubmit={handleAssignStaff}
                style={{
                  display: "flex",
                  flexDirection: "column",
                  gap: "12px",
                  padding: "14px",
                  background: "#f1f5f9",
                  borderRadius: "8px",
                }}
              >
                <div style={{ fontWeight: 600, fontSize: "13px", color: "#1e293b" }}>
                  + Thêm nhân viên vào ca này:
                </div>

                <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: "10px" }}>
                  <label style={{ display: "flex", flexDirection: "column", gap: "4px", fontSize: "12px" }}>
                    <span>Chọn nhân viên</span>
                    <select
                      required
                      value={selectedStaffId}
                      onChange={(e) => setSelectedStaffId(e.target.value)}
                      style={{ padding: "6px 8px", borderRadius: "6px", border: "1px solid #cbd5e1" }}
                    >
                      <option value="">-- Chọn Staff --</option>
                      {staff.map((p) => (
                        <option key={p.userId} value={p.userId}>
                          {p.userFullName} (#{p.userId})
                        </option>
                      ))}
                    </select>
                  </label>

                  <label style={{ display: "flex", flexDirection: "column", gap: "4px", fontSize: "12px" }}>
                    <span>Nhiệm vụ trực</span>
                    <select
                      value={selectedDuty}
                      onChange={(e) => setSelectedDuty(e.target.value)}
                      style={{ padding: "6px 8px", borderRadius: "6px", border: "1px solid #cbd5e1" }}
                    >
                      <option value="GATE">Trực cổng (GATE)</option>
                      <option value="SLOT_VERIFIER">Trực khu vực (SLOT_VERIFIER)</option>
                      <option value="BOTH">Trực cổng & khu vực (BOTH)</option>
                    </select>
                  </label>
                </div>

                <label style={{ display: "flex", flexDirection: "column", gap: "4px", fontSize: "12px" }}>
                  <span>Ghi chú phân công <span style={{ color: "#dc2626" }}>*</span></span>
                  <input
                    type="text"
                    required
                    maxLength={500}
                    value={assignNote}
                    onChange={(e) => setAssignNote(e.target.value)}
                    placeholder="Nhập ghi chú phân công (bắt buộc)…"
                    style={{ padding: "6px 8px", borderRadius: "6px", border: "1px solid #cbd5e1" }}
                  />
                </label>

                <div style={{ display: "flex", justifyContent: "flex-end", marginTop: "4px" }}>
                  <button
                    type="submit"
                    className="ops-btn-sm ops-btn-sm--primary"
                    disabled={busy || !selectedStaffId || !assignNote.trim()}
                  >
                    {busy ? "Đang lưu…" : "Xác nhận phân công"}
                  </button>
                </div>
              </form>}

              {/* Các thao tác ca nếu cần */}
              {activeModal.shift && (
                <div style={{ display: "flex", gap: "8px", justifyContent: "flex-end" }}>
                  {activeModal.shift.status === "PLANNED" &&
                    activeModal.shift.assignments?.length > 0 && modalTiming !== "ended" && (
                      <button
                        type="button"
                        className="ops-btn-sm ops-btn-sm--primary"
                        disabled={busy || !startable}
                        title={startable ? undefined : "Chỉ bắt đầu được trong giờ của ca."}
                        onClick={() => handleShiftAction("start")}
                      >
                        {modalTiming === "before" ? "Bắt đầu ca (chưa đến giờ)" : "Bắt đầu ca"}
                      </button>
                    )}
                  {activeModal.shift.status === "IN_PROGRESS" && (
                    <button
                      type="button"
                      className="ops-btn-sm ops-btn-sm--outline"
                      disabled={busy}
                      onClick={() => handleShiftAction("complete")}
                    >
                      Chốt ca
                    </button>
                  )}
                </div>
              )}
            </div>

            <div className="ops-modal__foot">
              <button
                type="button"
                className="ops-btn-sm ops-btn-sm--outline"
                onClick={() => setActiveModal(null)}
              >
                Đóng
              </button>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}
