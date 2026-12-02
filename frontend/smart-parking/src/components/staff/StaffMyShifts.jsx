import { useCallback, useEffect, useState } from "react";
import { operationsRequest } from "../../services/operationsApi.js";
import {
  ASSIGNMENT_STATUS_LABELS,
  DUTY_LABELS,
  SHIFT_LABELS,
  canClockIn,
  canClockOut,
  parseCash,
  shiftWindow,
} from "../../services/shiftSchedule.js";
import { Notice, StaffError, useStaffAction, useStaffQuery } from "./StaffUI.jsx";

const time = (value) => (value ? new Date(value).toLocaleTimeString("vi-VN", { hour: "2-digit", minute: "2-digit" }) : "—");
const money = (value) => (value == null ? "—" : `${new Intl.NumberFormat("vi-VN").format(value)} đ`);
const dayLabel = (dateStr) => {
  const [year, month, day] = dateStr.split("-");
  return `${day}/${month}/${year}`;
};

// Ca của chính Staff: xem lịch, Clock-in khi ca đã bắt đầu, Clock-out kèm tiền bàn giao.
export default function StaffMyShifts({ onBusyChange }) {
  const load = useCallback((signal) => operationsRequest("/staff/my-shifts", { signal }).then((r) => r.data ?? []), []);
  const shifts = useStaffQuery(load);
  const action = useStaffAction(onBusyChange);
  const [notice, setNotice] = useState("");
  const [now, setNow] = useState(() => new Date());
  const [cash, setCash] = useState({});

  useEffect(() => {
    const timer = setInterval(() => setNow(new Date()), 60_000);
    return () => clearInterval(timer);
  }, []);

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

  const items = shifts.data ?? [];
  return (
    <section className="staff-panel" aria-label="Ca của tôi">
      <div className="staff-panel-heading">
        <div>
          <h2>Ca của tôi</h2>
          <p>Ca được Manager phân công từ 7 ngày trước đến 14 ngày tới. Clock-in khi ca đã bắt đầu, Clock-out khi kết thúc và ghi số tiền bàn giao.</p>
        </div>
      </div>
      <StaffError error={shifts.error || action.error} />
      {notice && <Notice kind="success">{notice}</Notice>}
      {shifts.loading && <p>Đang tải ca của bạn…</p>}
      {!shifts.loading && !shifts.error && items.length === 0 && (
        <div className="staff-empty"><p>Bạn chưa được phân công ca nào trong khoảng này.</p></div>
      )}
      <div className="staff-list">
        {items.map((shift) => {
          const window = shiftWindow(shift.businessDate, shift.shiftCode);
          // Ca đã chốt mà Staff chưa từng Clock-in.
          const missedClockIn = shift.status === "ASSIGNED" && shift.shiftStatus === "COMPLETED";
          const waitingManager = shift.status === "ASSIGNED" && shift.shiftStatus === "PLANNED";
          return (
            <article key={shift.assignmentId} className="staff-list-item" aria-label={`${SHIFT_LABELS[shift.shiftCode] || shift.shiftCode} ${dayLabel(shift.businessDate)}`}>
              <div>
                <strong>{SHIFT_LABELS[shift.shiftCode] || shift.shiftCode} · {dayLabel(shift.businessDate)}</strong>
                <span> {window ? `${time(window.startsAt)} – ${time(window.endsAt)}` : ""} · {DUTY_LABELS[shift.dutyCode] || shift.dutyCode}</span>
              </div>
              <div>
                <span className="staff-badge">{missedClockIn ? "Không Clock-in" : ASSIGNMENT_STATUS_LABELS[shift.status] || shift.status}</span>
                {waitingManager && <small> Chờ quản lý bắt đầu ca.</small>}
              </div>
              <div>
                Vào ca: {time(shift.clockInAtUtc)} · Ra ca: {time(shift.clockOutAtUtc)}
                {shift.handoverCashAmount != null && <> · Bàn giao: {money(shift.handoverCashAmount)}</>}
              </div>
              {canClockIn(shift, now) && (
                <button type="button" className="staff-button staff-button--primary" disabled={action.busy} onClick={() => send(shift, "clock-in")}>
                  Clock-in
                </button>
              )}
              {canClockOut(shift) && (
                <form onSubmit={(event) => { event.preventDefault(); clockOut(shift); }}>
                  <label className="staff-field">
                    Tiền bàn giao (VNĐ, không bắt buộc)
                    <input
                      inputMode="numeric"
                      autoComplete="off"
                      value={cash[shift.shiftId] ?? ""}
                      disabled={action.busy}
                      onChange={(event) => setCash((current) => ({ ...current, [shift.shiftId]: event.target.value }))}
                    />
                  </label>
                  <button type="submit" className="staff-button staff-button--primary" disabled={action.busy}>Clock-out</button>
                </form>
              )}
            </article>
          );
        })}
      </div>
    </section>
  );
}
