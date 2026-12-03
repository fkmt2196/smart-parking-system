import { useEffect, useRef, useState } from "react";
import RequireRole from "../components/RequireRole.jsx";
import {
  Feedback,
  Pager,
  dateLabel,
  itemsOf,
  query,
  useMutation,
  useResource,
  write,
} from "../components/WorkspaceUI.jsx";
import "./AdminMonthlyPasses.css";

const pageSize = 20;
const maxPlanTermMonths = 12;
const emptyPlan = { code: "", name: "", lotId: "", termMonths: "1", priceAmount: "" };
const planStatuses = { DRAFT: "Chờ duyệt", APPROVED: "Đang bán", RETIRED: "Ngừng bán" };
const passStatuses = {
  PENDING: "Chờ thanh toán",
  SCHEDULED: "Sắp hiệu lực",
  ACTIVE: "Đang hiệu lực",
  EXPIRED: "Hết hạn",
  SUSPENDED: "Đã tạm khóa",
  CANCELLED: "Đã hủy",
};

const money = (amount) =>
  `${new Intl.NumberFormat("vi-VN").format(Number(amount) || 0)} ₫`;

function AdminMonthlyPassesContent() {
  const [view, setView] = useState("plans");
  const [revision, setRevision] = useState(0);
  const [planStatus, setPlanStatus] = useState("");
  const [planLotId, setPlanLotId] = useState("");
  const [passStatus, setPassStatus] = useState("");
  const [passLotId, setPassLotId] = useState("");
  const [page, setPage] = useState(1);
  const [planDraft, setPlanDraft] = useState(emptyPlan);
  const [retiringPlan, setRetiringPlan] = useState(null);
  const [suspendingPass, setSuspendingPass] = useState(null);
  const [suspendReason, setSuspendReason] = useState("");
  const action = useMutation();
  const retireCancelButtonRef = useRef(null);

  useEffect(() => {
    if (!retiringPlan) return undefined;
    const previousFocus = document.activeElement;
    const handleKeyDown = (event) => {
      if (event.key === "Escape" && !action.busy) setRetiringPlan(null);
    };
    document.addEventListener("keydown", handleKeyDown);
    retireCancelButtonRef.current?.focus();
    return () => {
      document.removeEventListener("keydown", handleKeyDown);
      if (previousFocus instanceof HTMLElement && previousFocus.isConnected) {
        previousFocus.focus();
      }
    };
  }, [retiringPlan, action.busy]);

  const lots = useResource(
    "/v1/parking-lots?pageNumber=1&pageSize=100&isActive=true",
    revision,
    { allPages: "pageNumber" },
  );
  const plans = useResource(
    view === "plans"
      ? `/v1/admin/subscription-plans?${query({ status: planStatus, lotId: planLotId })}`
      : null,
    revision,
  );
  const passes = useResource(
    view === "passes"
      ? `/v1/admin/parking-passes?${query({ status: passStatus, lotId: passLotId, page, pageSize })}`
      : null,
    revision,
  );

  const activeLots = itemsOf(lots.data).filter((lot) => lot.isActive !== false);
  const planItems = itemsOf(plans.data);
  const passItems = itemsOf(passes.data);
  const refresh = () => setRevision((value) => value + 1);

  function createPlan(event) {
    event.preventDefault();
    action.run(
      () =>
        write("/v1/subscription-plans", {
          code: planDraft.code.trim(),
          name: planDraft.name.trim(),
          lotId: Number(planDraft.lotId),
          termMonths: Number(planDraft.termMonths),
          priceAmount: Number(planDraft.priceAmount),
        }),
      () => {
        setPlanDraft(emptyPlan);
        refresh();
      },
    );
  }

  function approvePlan(plan) {
    action.run(() => write(`/v1/subscription-plans/${plan.id}/approve`, {}), refresh);
  }

  function retirePlan() {
    if (!retiringPlan) return;
    action.run(
      () => write(`/v1/subscription-plans/${retiringPlan.id}/retire`, {}),
      () => {
        setRetiringPlan(null);
        refresh();
      },
    );
  }

  function suspendPass(event) {
    event.preventDefault();
    if (!suspendingPass) return;
    action.run(
      () =>
        write(`/v1/parking-passes/${suspendingPass.id}/suspend`, {
          reason: suspendReason.trim(),
        }),
      () => {
        setSuspendingPass(null);
        setSuspendReason("");
        refresh();
      },
    );
  }

  return (
    <section className="workspace container admin-monthly-passes">
      <header className="workspace-heading">
        <div>
          <h1>Quản lý vé tháng</h1>
          <p>
            Tạo, duyệt hoặc ngừng bán gói vé tháng; xem các thẻ đã phát hành và tạm khóa khi cần.
          </p>
        </div>
        <button
          type="button"
          className="btn btn--outline"
          onClick={refresh}
          disabled={action.busy || lots.loading}
        >
          Làm mới
        </button>
      </header>

      <Feedback error={action.error} message={action.message} />
      {lots.error && <Feedback error={lots.error} />}

      <div className="workspace-tabs admin-monthly-passes__tabs" role="tablist" aria-label="Quản lý vé tháng">
        <button
          type="button"
          role="tab"
          aria-selected={view === "plans"}
          aria-controls="monthly-plans-panel"
          className={view === "plans" ? "is-active" : ""}
          onClick={() => setView("plans")}
        >
          Gói vé tháng
        </button>
        <button
          type="button"
          role="tab"
          aria-selected={view === "passes"}
          aria-controls="monthly-passes-panel"
          className={view === "passes" ? "is-active" : ""}
          onClick={() => setView("passes")}
        >
          Thẻ đã phát hành
        </button>
      </div>

      {view === "plans" ? (
        <div id="monthly-plans-panel" role="tabpanel" aria-label="Gói vé tháng">
          <section className="workspace-panel">
            <h2>Tạo gói vé tháng</h2>
            <p>
              Chọn thời hạn từ 1 đến {maxPlanTermMonths} tháng. Giá nhập là tổng tiền của
              toàn bộ gói; khách thanh toán đúng số tiền này, không nhân theo số tháng.
              Gói mới ở trạng thái chờ duyệt.
            </p>
            <form className="workspace-form" onSubmit={createPlan}>
              <fieldset disabled={action.busy || lots.loading || activeLots.length === 0}>
                <label>
                  Mã gói
                  <input
                    value={planDraft.code}
                    onChange={(event) => setPlanDraft({ ...planDraft, code: event.target.value })}
                    maxLength={50}
                    required
                  />
                </label>
                <label>
                  Tên gói
                  <input
                    value={planDraft.name}
                    onChange={(event) => setPlanDraft({ ...planDraft, name: event.target.value })}
                    maxLength={120}
                    required
                  />
                </label>
                <label>
                  Bãi đỗ
                  <select
                    value={planDraft.lotId}
                    onChange={(event) => setPlanDraft({ ...planDraft, lotId: event.target.value })}
                    required
                  >
                    <option value="">Chọn bãi</option>
                    {activeLots.map((lot) => (
                      <option key={lot.id} value={lot.id}>{lot.name}</option>
                    ))}
                  </select>
                </label>
                <label>
                  Thời hạn gói (tháng)
                  <select
                    value={planDraft.termMonths}
                    onChange={(event) => setPlanDraft({ ...planDraft, termMonths: event.target.value })}
                    required
                  >
                    {Array.from({ length: maxPlanTermMonths }, (_, index) => index + 1).map((months) => (
                      <option key={months} value={months}>{months} tháng</option>
                    ))}
                  </select>
                </label>
                <label>
                  Giá trọn gói (VND)
                  <input
                    type="number"
                    min="1"
                    max="100000000"
                    step="1"
                    value={planDraft.priceAmount}
                    onChange={(event) => setPlanDraft({ ...planDraft, priceAmount: event.target.value })}
                    required
                  />
                </label>
                <button className="btn btn--primary" type="submit">
                  Tạo gói chờ duyệt
                </button>
              </fieldset>
            </form>
            {!lots.loading && !lots.error && activeLots.length === 0 && (
              <p className="workspace-error" role="alert">Cần có bãi đang hoạt động để tạo gói.</p>
            )}
          </section>

          <section className="workspace-panel" aria-label="Danh sách gói vé tháng">
            <div className="workspace-heading">
              <div>
                <h2>Danh sách gói</h2>
                <p>Duyệt gói để đưa vào danh mục bán cho khách hàng.</p>
              </div>
            </div>
            <div className="workspace-filters">
              <label>
                Trạng thái gói
                <select value={planStatus} onChange={(event) => setPlanStatus(event.target.value)}>
                  <option value="">Tất cả</option>
                  <option value="DRAFT">Chờ duyệt</option>
                  <option value="APPROVED">Đang bán</option>
                  <option value="RETIRED">Ngừng bán</option>
                </select>
              </label>
              <label>
                Lọc theo bãi
                <select value={planLotId} onChange={(event) => setPlanLotId(event.target.value)}>
                  <option value="">Tất cả bãi</option>
                  {activeLots.map((lot) => (
                    <option key={lot.id} value={lot.id}>{lot.name}</option>
                  ))}
                </select>
              </label>
            </div>
            <Feedback loading={plans.loading} error={plans.error} />
            {!plans.loading && !plans.error && planItems.length === 0 && (
              <p>Chưa có gói vé tháng phù hợp bộ lọc.</p>
            )}
            {planItems.length > 0 && (
              <div className="workspace-table">
                <table>
                  <thead>
                    <tr>
                      <th>Gói</th>
                      <th>Bãi</th>
                      <th>Thời hạn</th>
                      <th>Giá gói</th>
                      <th>Hiệu lực</th>
                      <th>Trạng thái</th>
                      <th>Thao tác</th>
                    </tr>
                  </thead>
                  <tbody>
                    {planItems.map((plan) => (
                      <tr key={plan.id}>
                        <td><strong>{plan.name}</strong><small>{plan.code} · phiên bản {plan.version}</small></td>
                        <td>{plan.lotName || activeLots.find((lot) => lot.id === plan.lotId)?.name || `Bãi #${plan.lotId}`}</td>
                        <td>{plan.termMonths} tháng</td>
                        <td>{money(plan.priceAmount)}</td>
                        <td>{dateLabel(plan.effectiveFromUtc)} – {plan.effectiveToUtc ? dateLabel(plan.effectiveToUtc) : "Không thời hạn"}</td>
                        <td>{planStatuses[plan.status] || plan.status}</td>
                        <td>
                          <div className="admin-monthly-passes__actions">
                            {plan.status === "DRAFT" && (
                              <button
                                className="btn btn--primary"
                                type="button"
                                disabled={action.busy}
                                onClick={() => approvePlan(plan)}
                              >
                                Duyệt gói
                              </button>
                            )}
                            {plan.status === "APPROVED" && (
                              <button
                                className="btn btn--outline"
                                type="button"
                                disabled={action.busy}
                                onClick={() => setRetiringPlan(plan)}
                              >
                                Ngừng bán
                              </button>
                            )}
                            {plan.status === "RETIRED" && "—"}
                          </div>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
          </section>
          {retiringPlan && (
            <div
              className="admin-monthly-passes__modal-backdrop"
              role="presentation"
              onMouseDown={(event) => {
                if (event.target === event.currentTarget && !action.busy) {
                  setRetiringPlan(null);
                }
              }}
            >
              <section
                className="admin-monthly-passes__modal"
                role="dialog"
                aria-modal="true"
                aria-labelledby="retire-plan-title"
                aria-describedby="retire-plan-description"
              >
                <h2 id="retire-plan-title">Ngừng bán gói {retiringPlan.name}?</h2>
                <p id="retire-plan-description">
                  Khách hàng sẽ không thể tạo giao dịch mới cho gói này. Giao dịch đang chờ
                  thanh toán và thẻ đã phát hành không bị ảnh hưởng. Không thể mở bán lại
                  gói đã ngừng; hãy tạo phiên bản mới nếu cần.
                </p>
                <div className="admin-monthly-passes__actions">
                  <button
                    className="btn btn--outline"
                    type="button"
                    ref={retireCancelButtonRef}
                    disabled={action.busy}
                    onClick={() => setRetiringPlan(null)}
                  >
                    Hủy
                  </button>
                  <button
                    className="btn btn--primary"
                    type="button"
                    disabled={action.busy}
                    onClick={retirePlan}
                  >
                    {action.busy ? "Đang xử lý…" : "Xác nhận ngừng bán"}
                  </button>
                </div>
              </section>
            </div>
          )}
        </div>
      ) : (
        <div id="monthly-passes-panel" role="tabpanel" aria-label="Thẻ đã phát hành">
          <section className="workspace-panel">
            <div className="workspace-heading">
              <div>
                <h2>Thẻ tháng đã phát hành</h2>
                <p>Thẻ được tạo sau thanh toán thành công; chỉ thẻ đang hiệu lực mới có thể tạm khóa.</p>
              </div>
            </div>
            <div className="workspace-filters">
              <label>
                Trạng thái thẻ
                <select
                  value={passStatus}
                  onChange={(event) => { setPassStatus(event.target.value); setPage(1); }}
                >
                  <option value="">Tất cả</option>
                  {Object.entries(passStatuses).map(([status, label]) => (
                    <option key={status} value={status}>{label}</option>
                  ))}
                </select>
              </label>
              <label>
                Bãi đỗ
                <select
                  value={passLotId}
                  onChange={(event) => { setPassLotId(event.target.value); setPage(1); }}
                >
                  <option value="">Tất cả bãi</option>
                  {activeLots.map((lot) => (
                    <option key={lot.id} value={lot.id}>{lot.name}</option>
                  ))}
                </select>
              </label>
            </div>
            <Feedback loading={passes.loading} error={passes.error} />
            {!passes.loading && !passes.error && passItems.length === 0 && (
              <p>Chưa có thẻ tháng phù hợp bộ lọc.</p>
            )}
            {passItems.length > 0 && (
              <div className="workspace-table">
                <table>
                  <thead>
                    <tr>
                      <th>Chủ thẻ / xe</th>
                      <th>Gói / bãi</th>
                      <th>Thời hạn</th>
                      <th>Giá</th>
                      <th>Trạng thái</th>
                      <th>Thao tác</th>
                    </tr>
                  </thead>
                  <tbody>
                    {passItems.map((pass) => (
                      <tr key={pass.id}>
                        <td>
                          <strong>{pass.plateNumber || `Xe #${pass.vehicleId}`}</strong>
                          <small>{pass.ownerName || `Khách #${pass.ownerUserId}`} · {pass.ownerEmail || ""}</small>
                          <small>Thẻ #{pass.id}</small>
                        </td>
                        <td>{pass.planName || `Gói #${pass.planId}`}<small>{pass.lotName || `Bãi #${pass.lotId}`}</small></td>
                        <td>{dateLabel(pass.startsAtUtc)} – {dateLabel(pass.endsAtUtc)}</td>
                        <td>{money(pass.priceAmount)}</td>
                        <td>{passStatuses[pass.status] || pass.status}</td>
                        <td>
                          {pass.status === "ACTIVE" ? (
                            <button
                              className="btn btn--outline"
                              type="button"
                              disabled={action.busy}
                              onClick={() => { setSuspendingPass(pass); setSuspendReason(""); }}
                            >
                              Tạm khóa
                            </button>
                          ) : "—"}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
            {passItems.length > 0 && (
              <Pager
                page={page}
                data={passes.data}
                onChange={setPage}
                disabled={passes.loading}
              />
            )}
          </section>
          {suspendingPass && (
            <section className="workspace-panel" aria-label="Xác nhận tạm khóa thẻ">
              <h2>Tạm khóa thẻ #{suspendingPass.id}</h2>
              <form className="workspace-form" onSubmit={suspendPass}>
                <label className="admin-monthly-passes__reason">
                  Lý do tạm khóa
                  <textarea
                    value={suspendReason}
                    onChange={(event) => setSuspendReason(event.target.value)}
                    maxLength={500}
                    required
                    rows={3}
                  />
                </label>
                <div className="admin-monthly-passes__actions">
                  <button className="btn btn--primary" type="submit" disabled={action.busy || !suspendReason.trim()}>
                    Xác nhận tạm khóa
                  </button>
                  <button
                    className="btn btn--outline"
                    type="button"
                    disabled={action.busy}
                    onClick={() => setSuspendingPass(null)}
                  >
                    Hủy
                  </button>
                </div>
              </form>
            </section>
          )}
        </div>
      )}
    </section>
  );
}

export default function AdminMonthlyPasses() {
  return (
    <RequireRole role="ADMIN">
      <AdminMonthlyPassesContent />
    </RequireRole>
  );
}
