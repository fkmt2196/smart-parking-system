// @vitest-environment jsdom
import { act, cleanup, fireEvent, render, screen } from "@testing-library/react";
import { afterEach, expect, test, vi } from "vitest";
import { staffApi } from "../../services/staffApi.js";
import { CounterPayment } from "./CounterPayment.jsx";

afterEach(() => {
  cleanup();
  vi.restoreAllMocks();
});

const open = async (onPaid = vi.fn()) => {
  await act(async () => { render(<CounterPayment sessionId={58} onPaid={onPaid} />); });
  return onPaid;
};

test("free stay offers only a confirmation, no cash or QR collection", async () => {
  vi.spyOn(staffApi, "counterQuote").mockResolvedValue({ totalFee: 0, amountDue: 0, prepaidAmount: 0, graceMinutes: 15 });
  const record = vi.spyOn(staffApi, "recordCounterPayment").mockResolvedValue({});
  const onPaid = await open();

  expect(screen.getByText(/miễn phí trong 15 phút đầu/)).toBeTruthy();
  expect(screen.queryByRole("button", { name: /QR/ })).toBeNull();
  await act(async () => fireEvent.click(screen.getByRole("button", { name: "Xác nhận không thu thêm" })));
  expect(record).toHaveBeenCalledWith(58);
  expect(onPaid).toHaveBeenCalled();
});

test("shows the amount and does not record cash when the fee changed meanwhile", async () => {
  vi.spyOn(staffApi, "counterQuote")
    .mockResolvedValueOnce({ totalFee: 15000, amountDue: 15000, prepaidAmount: 0, graceMinutes: 15 })
    .mockResolvedValue({ totalFee: 30000, amountDue: 30000, prepaidAmount: 0, graceMinutes: 15 });
  const record = vi.spyOn(staffApi, "recordCounterPayment").mockResolvedValue({});
  await open();
  expect(screen.getByText("15.000 đ")).toBeTruthy();
  expect(screen.getByRole("button", { name: "Tạo QR chuyển khoản" })).toBeTruthy();

  const cash = () => screen.getByRole("button", { name: "Thu tiền tại quầy & xác nhận" });
  await act(async () => fireEvent.click(cash()));
  expect(record).not.toHaveBeenCalled();
  expect(screen.getByText("30.000 đ")).toBeTruthy();

  await act(async () => fireEvent.click(cash()));
  expect(record).toHaveBeenCalledTimes(1);
});

test("still allows collection when the quote cannot be loaded", async () => {
  vi.spyOn(staffApi, "counterQuote").mockRejectedValue(Object.assign(new Error("Không xem được phí tạm tính."), { status: 400 }));
  await open();

  expect(screen.getByRole("alert").textContent).toContain("Không xem được phí tạm tính");
  expect(screen.getByRole("button", { name: "Thu tiền tại quầy & xác nhận" }).disabled).toBe(false);
});
