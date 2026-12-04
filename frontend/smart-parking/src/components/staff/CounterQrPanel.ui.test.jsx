// @vitest-environment jsdom
import { act, cleanup, fireEvent, render, screen } from "@testing-library/react";
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import { staffApi } from "../../services/staffApi.js";
import { CounterQrPanel, QR_POLL_MS } from "./CounterQrPanel.jsx";

beforeEach(() => vi.useFakeTimers());
afterEach(() => {
  cleanup();
  vi.useRealTimers();
  vi.restoreAllMocks();
});

const created = { status: "PENDING", amountDue: 35000, checkoutUrl: "https://pay.payos.vn/web/abc", accountNumber: "123", accountName: "BAI XE", description: "GUIXE58" };

test("shows the QR link and reports payment only after Core returns PAID", async () => {
  vi.spyOn(staffApi, "createCounterQr").mockResolvedValue(created);
  const status = vi.spyOn(staffApi, "counterQr")
    .mockResolvedValueOnce({ status: "PENDING", amountDue: 35000, checkoutUrl: null })
    .mockResolvedValueOnce({ status: "PAID", amountDue: 35000 });
  const onPaid = vi.fn();
  render(<CounterQrPanel sessionId={58} onPaid={onPaid} />);

  await act(async () => fireEvent.click(screen.getByRole("button", { name: "Tạo QR chuyển khoản" })));
  expect(screen.getByRole("link", { name: "Mở mã QR cho khách quét" }).href).toBe(created.checkoutUrl);

  await act(() => vi.advanceTimersByTimeAsync(QR_POLL_MS));
  expect(onPaid).not.toHaveBeenCalled();
  expect(screen.getByRole("link", { name: "Mở mã QR cho khách quét" })).toBeTruthy();

  await act(() => vi.advanceTimersByTimeAsync(QR_POLL_MS));
  expect(onPaid).toHaveBeenCalledTimes(1);
  expect(screen.queryByRole("link")).toBeNull();
  await act(() => vi.advanceTimersByTimeAsync(QR_POLL_MS * 2));
  expect(status).toHaveBeenCalledTimes(2);
});

test("shows why the QR could not be created", async () => {
  vi.spyOn(staffApi, "createCounterQr").mockRejectedValue(Object.assign(new Error("PayOS chưa được cấu hình"), { status: 400 }));
  render(<CounterQrPanel sessionId={58} onPaid={vi.fn()} />);

  await act(async () => fireEvent.click(screen.getByRole("button", { name: "Tạo QR chuyển khoản" })));

  expect(screen.getByRole("alert").textContent).toContain("PayOS chưa được cấu hình");
});
