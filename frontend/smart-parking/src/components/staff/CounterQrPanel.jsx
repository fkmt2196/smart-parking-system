import { useEffect, useRef, useState } from "react";
import { staffApi } from "../../services/staffApi.js";
import { Notice, StaffError, useStaffAction } from "./StaffUI.jsx";

export const QR_POLL_MS = 5000;
const money = (value) => `${Number(value || 0).toLocaleString("vi-VN")} đ`;

// Thu phí bằng QR chuyển khoản PayOS. UI chỉ báo đã trả khi Core trả về PAID, không tin trang chuyển hướng.
export function CounterQrPanel({ sessionId, disabled, onBusyChange, onPaid }) {
  const [qr, setQr] = useState(null);
  const [pollError, setPollError] = useState(null);
  const action = useStaffAction(onBusyChange);
  const paidRef = useRef(onPaid);
  paidRef.current = onPaid;

  const apply = async (next) => {
    if (!next) return;
    // Lần kiểm tra chỉ trả trạng thái và số tiền; giữ lại link đã nhận lúc tạo.
    setQr((current) => (next.status === "PENDING" ? { ...current, ...compact(next) } : next));
    if (next.status === "PAID") await paidRef.current();
  };

  const pending = qr?.status === "PENDING";
  useEffect(() => {
    if (!pending) return undefined;
    const controller = new AbortController();
    let timer;
    const poll = async () => {
      try {
        const next = await staffApi.counterQr(sessionId, controller.signal);
        if (controller.signal.aborted) return;
        setPollError(null);
        await apply(next);
        if (next?.status !== "PENDING") return;
      } catch (error) {
        if (controller.signal.aborted) return;
        setPollError(error);
      }
      timer = setTimeout(poll, QR_POLL_MS);
    };
    timer = setTimeout(poll, QR_POLL_MS);
    return () => {
      controller.abort();
      clearTimeout(timer);
    };
  }, [pending, sessionId]);

  return (
    <div style={{ marginTop: 12 }}>
      {!pending && qr?.status !== "PAID" && (
        <button
          type="button"
          className="staff-button staff-button--primary"
          disabled={disabled || action.busy}
          onClick={() => action.run(async () => {
            setPollError(null);
            await apply(await staffApi.createCounterQr(sessionId));
          })}
        >
          {action.busy ? "Đang tạo mã QR…" : "Tạo QR chuyển khoản"}
        </button>
      )}
      {qr?.status === "CANCELLED" && (
        <Notice kind="warning">Mã QR đã hết hạn hoặc bị hủy. Tạo mã mới nếu khách vẫn muốn chuyển khoản.</Notice>
      )}
      {qr?.status === "PAID" && <Notice kind="success">Đã nhận chuyển khoản {money(qr.amountDue)}.</Notice>}
      {pending && (
        <Notice kind="warning">
          <strong>Chờ khách chuyển khoản {money(qr.amountDue)}.</strong>
          {qr.accountNumber && (
            <span style={{ display: "block" }}>
              {qr.accountName} · STK {qr.accountNumber} · Nội dung: {qr.description}
            </span>
          )}
          {qr.checkoutUrl && (
            <a
              className="staff-button staff-button--primary"
              href={qr.checkoutUrl}
              target="_blank"
              rel="noreferrer"
            >
              Mở mã QR cho khách quét
            </a>
          )}
          <span style={{ display: "block" }}>Hệ thống tự kiểm tra mỗi vài giây và chỉ cho xe ra khi đã nhận tiền.</span>
        </Notice>
      )}
      <StaffError error={action.error || pollError} />
    </div>
  );
}

const compact = (value) => Object.fromEntries(Object.entries(value).filter(([, item]) => item !== null && item !== undefined));
