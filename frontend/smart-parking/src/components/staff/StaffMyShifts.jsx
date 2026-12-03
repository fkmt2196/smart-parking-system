import { useCallback, useEffect, useMemo, useState } from "react";
import { operationsRequest } from "../../services/operationsApi.js";
import {
  ASSIGNMENT_STATUS_LABELS,
  DUTY_LABELS,
  SHIFT_LABELS,
  addDays,
  canClockIn,
  canClockOut,
  dateKey,
  mondayOf,
  parseCash,
  shiftWindow,
  weekQuery,
} from "../../services/shiftSchedule.js";
import { Notice, StaffError, useStaffAction, useStaffQuery } from "./StaffUI.jsx";

const time = (value) => (value ? new Date(value).toLocaleTimeString("vi-VN", { hour: "2-digit", minute: "2-digit" }) : "—");
const money = (value) => (value == null ? "—" : `${new Intl.NumberFormat("vi-VN").format(value)} đ`);
const shortDate = (date) => `${String(date.getDate()).padStart(2, "0")}/${String(date.getMonth() + 1).padStart(2, "0")}`;
const DAY_NAMES = ["Thứ 2", "Thứ 3", "Thứ 4", "Thứ 5", "Thứ 6", "Thứ 7", "Chủ nhật"];
const ROWS = ["MORNING", "AFTERNOON", "NIGHT"];
const ICONS = { MORNING: "S", AFTERNOON: "C", NIGHT: "Đ" };
// Dùng lại màu ô của màn Quản lý ca: vàng = sắp làm, xanh = đang làm, hồng = đã qua.
const SLOT_CLASS = { upcoming: "shift-slot--upcoming", working: "shift-slot--empty", done: "shift-slot--ended", missed: "shift-slot--ended" };
const DUTY_SHORT = { GATE: "Cổng", SLOT_VERIFIER: "Khu vực", BOTH: "Cổng & khu vực" };

// Màu ô theo trạng thái để nhìn lướt là biết: xanh dương = sắp làm, xanh lá = đang làm,
// xám = đã xong, đỏ = bỏ lỡ.
function cellTone(shift) {
  if (shift.status === "CLOCKED_IN") return "working";
  if (shift.status === "PENDING_RECONCILIATION" || shift.status === "VERIFIED") return "done";
  if (shift.shiftStatus === "COMPLETED") return "missed";
  return "upcoming";
}

function statusText(shift) {
  if (shift.status === "ASSIGNED" && shift.shiftStatus === "COMPLETED") return "Không Clock-in";
  if (shift.status === "ASSIGNED" && shift.shiftStatus === "IN_PROGRESS") return "Chờ Clock-in";
  return ASSIGNMENT_STATUS_LABELS[shift.status] || shift.status;
}

// Ca của chính Staff dạng thời khóa biểu theo tuần: Clock-in khi ca đã bắt đầu, Clock-out kèm tiền bàn giao.
export default function StaffMyShifts({ onBusyChange, lots = [] }) {
  const [monday, setMonday] = useState(() => mondayOf(new Date()));
  const query = weekQuery(monday);
  const load = useCallback(
    (signal) => operationsRequest(`/staff/my-shifts?${query}`, { signal }).then((r) => r.data ?? []),
    [query],
  );
  const shifts = useStaffQuery(load);
  const action = useStaffAction(onBusyChange);
  const [notice, setNotice] = useState("");
  const [now, setNow] = useState(() => new Date());
  const [cash, setCash] = useState({});
  const [selectedId, setSelectedId] = useState(null);

  useEffect(() => {
    const timer = setInterval(() => setNow(new Date()), 60_000);
    return () => clearInterval(timer);
  }, []);

  const items = useMemo(() => shifts.data ?? [], [shifts.data]);
  const days = useMemo(() => Array.from({ length: 7 }, (_, index) => addDays(monday, index)), [monday]);
  const todayKey = dateKey(now);
  const lotName = (lotId) => lots.find((lot) => String(lot.lotId) === String(lotId))?.lotName || `Bãi #${lotId}`;
  // Một Staff có thể có nhiều ca cùng khung giờ (dữ liệu xếp ở nhiều bãi): giữ hết, ca đang chạy lên trước.
  const byCell = useMemo(() => {
    const rank = (item) => (item.status === "CLOCKED_IN" ? 0 : item.shiftStatus === "IN_PROGRESS" ? 1 : 2);
    const map = new Map();
    for (const item of items) {
      const key = `${item.businessDate}|${item.shiftCode}`;
      map.set(key, [...(map.get(key) ?? []), item].sort((a, b) => rank(a) - rank(b)));
    }
    return map;
  }, [items]);

  // Mở sẵn ca cần thao tác nhất: đang làm > chờ Clock-in > ca đầu tiên của tuần.
  const selected = useMemo(() => {
    const picked = items.find((item) => item.assignmentId === selectedId);
    if (picked) return picked;
    return (
      items.find((item) => item.status === "CLOCKED_IN") ||
      items.find((item) => canClockIn(item, now)) ||
      items.find((item) => item.businessDate === todayKey) ||
      items[0] ||
      null
    );
  }, [items, selectedId, now, todayKey]);

  const send = (shift, kind, body) =>
    action.run(async () => {
      setNotice("");
      const result = await operationsRequest(`/staff/shifts/${shift.shiftId}/${kind}`, {
        method: "POST",
        ...(body ? { body: JSON.stringify(body) } : {}),
      });
      setNotice(result.message || "Đã cập nhật ca.");
      shifts.reload();
    });

  const clockOut = (shift) => {
    const parsed = parseCash(cash[shift.shiftId]);
    if (!parsed.ok) {
      action.setError(new Error("Số tiền bàn giao phải là số nguyên không âm (VNĐ)."));
      return;
    }
    return send(shift, "clock-out", { handoverCashAmount: parsed.amount });
  };

  const thisMonday = dateKey(mondayOf(now));
  const sameSlot = selected ? byCell.get(`${selected.businessDate}|${selected.shiftCode}`) ?? [] : [];
  const selectedWindow = selected ? shiftWindow(selected.businessDate, selected.shiftCode) : null;

  return (
    <section className="staff-panel my-timetable" aria-label="Ca của tôi">
      <div className="staff-panel-heading">
        <div>
          <h2>Ca của tôi</h2>
          <p>Thời khóa biểu tuần {shortDate(days[0])} – {shortDate(days[6])}. Bấm vào một ca để xem chi tiết, Clock-in hoặc Clock-out.</p>
        </div>
        <div className="my-timetable__nav">
          <button type="button" className="staff-button staff-button--secondary" aria-label="Tuần trước" onClick={() => setMonday(addDays(monday, -7))}>◀</button>
          <button type="button" className="staff-button staff-button--secondary" disabled={dateKey(monday) === thisMonday} onClick={() => setMonday(mondayOf(new Date()))}>Tuần này</button>
          <button type="button" className="staff-button staff-button--secondary" aria-label="Tuần sau" onClick={() => setMonday(addDays(monday, 7))}>▶</button>
        </div>
      </div>
      <StaffError error={shifts.error || action.error} />
      {notice && <Notice kind="success">{notice}</Notice>}
      {shifts.loading && <p>Đang tải ca của bạn…</p>}

      {/* Cùng kiểu bảng với màn Quản lý ca của Manager. */}
      <div className="timetable-wrapper">
        <table className="timetable-grid">
          <thead>
            <tr>
              <th className="shift-header-col">Khung ca</th>
              {days.map((day, index) => (
                <th key={dateKey(day)} className={dateKey(day) === todayKey ? "is-today" : ""}>
                  <div>{DAY_NAMES[index]}</div>
                  <small style={{ fontWeight: "normal", color: "#64748b" }}>{day.getDate()}/{day.getMonth() + 1}</small>
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {ROWS.map((code) => {
              const sample = shiftWindow(dateKey(monday), code);
              return (
                <tr key={code}>
                  <td className="shift-header-col">
                    <div style={{ fontSize: "14px" }}>{ICONS[code]}</div>
                    <strong>{SHIFT_LABELS[code]}</strong>
                    <div style={{ fontSize: "11px", color: "#64748b" }}>{time(sample?.startsAt)} – {time(sample?.endsAt)}</div>
                  </td>
                  {days.map((day) => {
                    const key = dateKey(day);
                    const cellShifts = byCell.get(`${key}|${code}`) ?? [];
                    const shift = cellShifts[0];
                    if (!shift) return <td key={key} />;
                    const tone = cellTone(shift);
                    return (
                      <td key={key}>
                        <button
                          type="button"
                          className={`shift-slot ${SLOT_CLASS[tone]}${shift.assignmentId === selected?.assignmentId ? " is-selected" : ""}`}
                          style={{ width: "100%", textAlign: "left", font: "inherit" }}
                          aria-label={`${SHIFT_LABELS[code]} ${shortDate(day)}: ${DUTY_LABELS[shift.dutyCode] || shift.dutyCode}, ${statusText(shift)}${cellShifts.length > 1 ? `, còn ${cellShifts.length - 1} ca trùng giờ` : ""}`}
                          aria-pressed={shift.assignmentId === selected?.assignmentId}
                          onClick={() => setSelectedId(shift.assignmentId)}
                        >
                          <div className="shift-slot__top">
                            <span>{SHIFT_LABELS[code]}</span>
                            <span className="shift-slot__badge">{statusText(shift)}</span>
                          </div>
                          <div className="shift-slot__roster">
                            <div className="shift-slot__person">
                              <span>{DUTY_LABELS[shift.dutyCode] || shift.dutyCode}</span>
                            </div>
                            {shift.note && (
                              <div className="shift-slot__note" style={{ fontSize: "11px", opacity: 0.85, overflow: "hidden", textOverflow: "ellipsis", whiteSpace: "nowrap" }}>
                                Ghi chú: {shift.note}
                              </div>
                            )}
                          </div>
                          <div className="shift-slot__bottom">
                            {cellShifts.length > 1 ? `+${cellShifts.length - 1} ca trùng giờ` : lotName(shift.lotId)}
                          </div>
                        </button>
                      </td>
                    );
                  })}
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>

      {!shifts.loading && !shifts.error && items.length === 0 && (
        <div className="staff-empty"><p>Tuần này bạn chưa được phân công ca nào.</p></div>
      )}

      {selected && (
        <article className="my-timetable__detail" aria-label={`Chi tiết ${SHIFT_LABELS[selected.shiftCode] || selected.shiftCode}`}>
          <header>
            <h3>{SHIFT_LABELS[selected.shiftCode] || selected.shiftCode} · {selected.businessDate.split("-").reverse().join("/")}</h3>
            <span className={`my-timetable__chip my-timetable__chip--${cellTone(selected)}`}>{statusText(selected)}</span>
          </header>
          {sameSlot.length > 1 && (
            <div className="my-timetable__overlap" role="group" aria-label="Các ca trùng giờ">
              <span>Bạn có {sameSlot.length} ca cùng khung giờ này:</span>
              {sameSlot.map((shift) => (
                <button
                  key={shift.assignmentId}
                  type="button"
                  className={`staff-button staff-button--secondary${shift.assignmentId === selected.assignmentId ? " is-active" : ""}`}
                  aria-pressed={shift.assignmentId === selected.assignmentId}
                  onClick={() => setSelectedId(shift.assignmentId)}
                >
                  {lotName(shift.lotId)} · {statusText(shift)}
                </button>
              ))}
            </div>
          )}
          <dl>
            <div><dt>Giờ ca</dt><dd>{selectedWindow ? `${time(selectedWindow.startsAt)} – ${time(selectedWindow.endsAt)}` : "—"}</dd></div>
            <div><dt>Bãi</dt><dd>{lotName(selected.lotId)}</dd></div>
            <div><dt>Nhiệm vụ</dt><dd>{DUTY_LABELS[selected.dutyCode] || selected.dutyCode}</dd></div>
            {selected.note && <div><dt>Ghi chú</dt><dd>{selected.note}</dd></div>}
            <div><dt>Vào ca</dt><dd>{time(selected.clockInAtUtc)}</dd></div>
            <div><dt>Ra ca</dt><dd>{time(selected.clockOutAtUtc)}</dd></div>
            {selected.handoverCashAmount != null && <div><dt>Bàn giao</dt><dd>{money(selected.handoverCashAmount)}</dd></div>}
          </dl>
          {selected.status === "ASSIGNED" && selected.shiftStatus === "PLANNED" && <p className="my-timetable__hint">Chờ quản lý bắt đầu ca.</p>}
          {canClockIn(selected, now) && (
            <button type="button" className="staff-button staff-button--primary" disabled={action.busy} onClick={() => send(selected, "clock-in")}>
              Clock-in
            </button>
          )}
          {canClockOut(selected) && (
            <form onSubmit={(event) => { event.preventDefault(); clockOut(selected); }}>
              <label className="staff-field">
                Tiền bàn giao (VNĐ, không bắt buộc)
                <input
                  inputMode="numeric"
                  autoComplete="off"
                  value={cash[selected.shiftId] ?? ""}
                  disabled={action.busy}
                  onChange={(event) => setCash((current) => ({ ...current, [selected.shiftId]: event.target.value }))}
                />
              </label>
              <button type="submit" className="staff-button staff-button--primary" disabled={action.busy}>Clock-out</button>
            </form>
          )}
        </article>
      )}
    </section>
  );
}
