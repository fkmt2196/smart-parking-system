import { useCallback, useEffect, useState } from "react";
import { staffApi } from "../../services/staffApi.js";
import { CounterQrPanel } from "./CounterQrPanel.jsx";
import { Notice, StaffError, useStaffAction } from "./StaffUI.jsx";

export const QUOTE_REFRESH_MS = 60000;
const money = (value) => `${Number(value || 0).toLocaleString("vi-VN")} đ`;
const isQuote = (value) => Number.isFinite(value?.amountDue) && Number.isFinite(value?.totalFee);

// Thu phí tại cổng ra: nhân viên thấy số tiền trước, phí 0 đồng thì chỉ cần xác nhận.
export function CounterPayment({ sessionId, disabled, onBusyChange, onPaid }) {
  const [quote, setQuote] = useState(null);
  const [quoteError, setQuoteError] = useState(null);
  const [loading, setLoading] = useState(true);
  const [changed, setChanged] = useState(false);
  const action = useStaffAction(onBusyChange);

  const load = useCallback(async (signal) => {
    try {
      const next = await staffApi.counterQuote(sessionId, signal);
      if (signal?.aborted) return null;
      if (!isQuote(next)) throw new Error("Chưa xem được phí tạm tính.");
      setQuote(next);
      setQuoteError(null);
      return next;
    } catch (error) {
      if (!signal?.aborted) {
        setQuote(null);
        setQuoteError(error);
      }
      return null;
    } finally {
      if (!signal?.aborted) setLoading(false);
    }
  }, [sessionId]);

  useEffect(() => {
    const controller = new AbortController();
    load(controller.signal);
    const timer = setInterval(() => load(controller.signal), QUOTE_REFRESH_MS);
    return () => {
      controller.abort();
      clearInterval(timer);
    };
  }, [load]);

  const free = quote?.amountDue === 0;
  const collect = () => action.run(async () => {
    setChanged(false);
    // Phí tăng theo giờ: tính lại ngay trước khi ghi nhận để không ghi khác số nhân viên vừa thấy.
    if (quote) {
      const latest = await load();
      if (!latest) return;
      if (latest.amountDue !== quote.amountDue) {
        setChanged(true);
        return;
      }
    }
    await staffApi.recordCounterPayment(sessionId);
    await onPaid();
  });

  return (
    <div style={{ marginTop: 12 }}>
      {loading && <p role="status">Đang tính phí…</p>}
      {quote && (
        <div aria-live="polite">
          <p style={{ margin: "0 0 4px" }}>
            {free ? "Không phải thu thêm: " : "Cần thu: "}
            <strong style={{ fontSize: "1.35em" }}>{money(quote.amountDue)}</strong>
          </p>
          <p style={{ margin: "0 0 8px" }}>
            {quote.totalFee === 0
              ? `Xe được miễn phí trong ${quote.graceMinutes} phút đầu (không áp dụng khung đêm).`
              : quote.prepaidAmount > 0
                ? `Phí gửi xe ${money(quote.totalFee)}, đã trừ tiền cọc ${money(quote.prepaidAmount)}.`
                : "Phí tạm tính tại thời điểm hiện tại."}{" "}
            <button type="button" className="staff-text-button" disabled={disabled || action.busy} onClick={() => load()}>
              Tính lại phí
            </button>
          </p>
        </div>
      )}
      {changed && <Notice kind="warning">Phí vừa thay đổi. Kiểm tra số mới rồi bấm lại.</Notice>}
      <StaffError error={quoteError} />
      <button
        type="button"
        className="staff-button staff-button--primary"
        disabled={disabled || loading || action.busy}
        onClick={collect}
      >
        {action.busy ? "Đang ghi nhận…" : free ? "Xác nhận không thu thêm" : "Thu tiền tại quầy & xác nhận"}
      </button>
      <StaffError error={action.error} />
      {!free && (
        <CounterQrPanel sessionId={sessionId} disabled={disabled} onBusyChange={onBusyChange} onPaid={onPaid} />
      )}
    </div>
  );
}
