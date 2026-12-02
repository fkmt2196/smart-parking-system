import { useCallback, useEffect, useState } from "react";
import { useSearchParams } from "react-router-dom";
import RequireRole from "../components/RequireRole.jsx";
import StaffBookings from "../components/staff/StaffBookings.jsx";
import GateOperations from "../components/staff/GateOperations.jsx";
import StaffMyShifts from "../components/staff/StaffMyShifts.jsx";
import { TicketVerification } from "../components/staff/TicketOperations.jsx";
import "../operations.css";
import {
  Notice,
  StaffError,
  StaffIcon,
  useStaffQuery,
} from "../components/staff/StaffUI.jsx";
import { staffApi } from "../services/staffApi.js";
import { operationsRequest } from "../services/operationsApi.js";
import { DUTY_LABELS, activeShiftDuty } from "../services/shiftSchedule.js";
import "../staff.css";

const views = [
  { id: "bookings", name: "Xe đặt qua web", description: "Xác nhận xe đặt trước đến cổng" },
  { id: "entry", name: "Cổng: xe vào / xe ra", description: "Quét biển số cho xe vào hoặc ra bãi" },
  {
    id: "verify",
    name: "Xác nhận chỗ đậu",
    description: "Kiểm tra ô cảm biến báo có xe, đối chiếu biển số và xác nhận vào hệ thống",
  },
  { id: "shifts", name: "Ca của tôi", description: "Xem ca được phân công, Clock-in và Clock-out" },
];

function StaffContent() {
  const [params, setParams] = useSearchParams();
  const requestedView = params.get("view") || "entry";
  // Liên kết cũ tới màn xe vào/xe ra riêng đều mở màn cổng chung.
  const selectedView = ["exit", "pass-entry"].includes(requestedView) ? "entry" : requestedView;
  const [selectedLotId, setSelectedLotId] = useState(params.get("lotId") || "");
  const [revision, setRevision] = useState(0);
  const [busy, setBusy] = useState(false);
  const [newBookingsCount, setNewBookingsCount] = useState(0);
  const loadLots = useCallback(async (signal) => {
    const result = await staffApi.assignedLots(signal);
    if (!Array.isArray(result))
      throw new Error(
        "Chưa tải được danh sách bãi được phân công. Vui lòng thử lại.",
      );
    return result;
  }, []);
  const lots = useStaffQuery(loadLots);
  const lot =
    lots.data?.find((item) => String(item.lotId) === selectedLotId) ||
    lots.data?.[0];
  const lotId = lot?.lotId;
  // Tài khoản Staff luôn thấy đầy đủ workspace. Backend sẽ chặn thao tác nếu
  // chưa được Manager đưa vào một ca đang chạy với nhiệm vụ phù hợp.
  const loadMyShifts = useCallback((signal) => operationsRequest("/staff/my-shifts", { signal }).then((r) => r.data ?? []), []);
  const myShifts = useStaffQuery(loadMyShifts);
  const activeDuty = activeShiftDuty(myShifts.data, lotId) ?? lot?.duty;
  const visibleViews = views;
  const defaultView = activeDuty === "SLOT_VERIFIER"
    ? views.find((item) => item.id === "verify")
    : views.find((item) => item.id === "entry");
  // "Xe đặt qua web" mở từ sidebar/thông báo, không có tab riêng trong dãy tab.
  const view = activeDuty === "SLOT_VERIFIER" && selectedView === "entry"
    ? defaultView
    : visibleViews.find((item) => item.id === selectedView) ||
      defaultView ||
      views.find((item) => item.id === "entry");
  useEffect(() => {
    if (!lot || view.id === requestedView) return;
    setParams((previous) => {
      const next = new URLSearchParams(previous);
      next.set("view", view.id);
      return next;
    }, { replace: true });
  }, [lot, view.id, requestedView, setParams]);
  const loadCapacity = useCallback(
    async (signal) =>
      lotId
        ? {
            lotId,
            value: await staffApi.capacity(lotId, signal),
            time: new Date(),
          }
        : null,
    [lotId, revision],
  );
  const capacity = useStaffQuery(loadCapacity);
  const refresh = () => setRevision((value) => value + 1);
  const open = (nextView, sessionId) =>
    setParams({
      view: nextView,
      ...(sessionId ? { sessionId: String(sessionId) } : {}),
    });
  const currentCapacity = capacity.data?.lotId === lotId ? capacity.data : null;
  const count = (key) =>
    capacity.loading || !currentCapacity
      ? "—"
      : (currentCapacity.value?.[key] ?? "—");
  const props = { lot, revision, onChanged: refresh, onBusyChange: setBusy };

  return (
    <div className="staff-workspace container">
      <StaffError error={lots.error} />
      {lots.error && (
        <button
          className="staff-button staff-button--secondary"
          onClick={lots.reload}
        >
          Tải lại bãi được phân công
        </button>
      )}
      {lots.loading && <Notice>Đang tải các bãi được phân công…</Notice>}
      {!lots.loading && !lots.error && !lots.data?.length && (
        <section className="staff-panel staff-empty">
          <StaffIcon name="pin" size={38} />
          <h2>Chưa có bãi được phân công</h2>
          <p>
            Liên hệ Admin để được phân công bãi và nhiệm vụ trước khi tiếp nhận
            xe.
          </p>
        </section>
      )}
      {lot && (
        <>
          <section className="staff-context-bar" aria-label="Bãi đang làm việc">
            <div className="staff-context-select">
              <StaffIcon name="pin" size={23} />
              <label htmlFor="staff-lot">
                Bãi đang làm việc
                <select
                  id="staff-lot"
                  value={lotId}
                  disabled={busy}
                  onChange={(event) => {
                    setSelectedLotId(event.target.value);
                    setParams({ view: view.id });
                  }}
                >
                  {lots.data.map((item) => (
                    <option key={item.lotId} value={item.lotId}>
                      {item.lotName}
                      {activeShiftDuty(myShifts.data, item.lotId) ? ` (Ca đang trực: ${DUTY_LABELS[activeShiftDuty(myShifts.data, item.lotId)] ?? ""})` : ""}
                      {!item.isActive ? " · Đóng nhận xe" : ""}
                    </option>
                  ))}
                </select>
              </label>
            </div>
            <div className="staff-context-meta">
              <span
                className={`staff-lot-state ${lot.isActive ? "is-open" : ""}`}
              >
                <i />
                {lot.isActive ? "Đang nhận xe" : "Đóng nhận xe"}
              </span>
              <button
                className="staff-button staff-button--refresh"
                disabled={busy || capacity.loading}
                onClick={refresh}
              >
                <StaffIcon name="refresh" />
                {capacity.loading ? "Đang tải…" : "Làm mới"}
              </button>
            </div>
          </section>
          <div className="staff-metrics" aria-label="Tình trạng bãi">
            <article>
              <span>Chỗ trống khu bình thường</span>
              <strong>
                {count("availableForWalkIn")}
                <small>chỗ</small>
              </strong>
            </article>
            <article>
              <span>Phiên đang hoạt động</span>
              <strong>
                {count("activeSessionsCount")}
                <small>xe</small>
              </strong>
            </article>
            <article>
              <span>Chờ đối soát vị trí</span>
              <strong>
                {count("unassignedSessionsCount")}
                <small>xe</small>
              </strong>
            </article>
            <article>
              <span>Ô cảm biến báo có xe</span>
              <strong>
                {count("physicalOccupiedSlotsCount")}
                <small>ô</small>
              </strong>
            </article>
          </div>
          <StaffError error={capacity.error} />
          {newBookingsCount > 0 && view.id !== "bookings" && <Notice kind="success">Có {newBookingsCount} đặt chỗ mới. <button className="staff-text-button" disabled={busy} onClick={() => open("bookings")}>Xem xe đặt qua web</button></Notice>}
          <section hidden={view.id !== "bookings"} aria-label="Xe đặt qua web">
            <StaffBookings key={lotId} lotId={lotId} lotIsActive={lot.isActive} revision={revision} onChanged={refresh} onBusyChange={setBusy} onNewBookingsChange={setNewBookingsCount} />
          </section>

          <div className="staff-workspace-meta">
            <span>{view.description}</span>
            <span>
              {currentCapacity
                ? `Cập nhật lúc ${currentCapacity.time.toLocaleTimeString("vi-VN", { hour: "2-digit", minute: "2-digit" })}`
                : "Đang kiểm tra dữ liệu bãi"}
            </span>
          </div>
          {view.id !== "bookings" && <section
            className="staff-view"
            id={`staff-panel-${view.id}`}
            aria-label={view.name}
            key={`${lotId}-${view.id}`}
          >
            {view.id === "entry" && (
              <GateOperations
                {...props}
                initialSessionId={params.get("sessionId")}
                onOpen={open}
              />
            )}
            {view.id === "shifts" && <StaffMyShifts onBusyChange={setBusy} lots={lots.data ?? []} />}
            {view.id === "verify" && (
              <TicketVerification
                {...props}
                initialSessionId={params.get("sessionId")}
              />
            )}
          </section>}
          <p className="staff-permission-note">
            Thao tác được kiểm tra theo nhiệm vụ và bãi được phân công. Nếu bị
            từ chối quyền, liên hệ quản lý để kiểm tra phân công.
          </p>
        </>
      )}
    </div>
  );
}

export default function StaffWorkspace() {
  return (
    <RequireRole role="STAFF">
      <StaffContent />
    </RequireRole>
  );
}
