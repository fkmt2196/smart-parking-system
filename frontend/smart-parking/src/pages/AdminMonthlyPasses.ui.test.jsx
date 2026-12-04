import { afterEach, beforeEach, expect, it, vi } from "vitest";
import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router-dom";
import AdminMonthlyPasses from "./AdminMonthlyPasses.jsx";
import { clearAuthSession, setAuthSession } from "../services/authSession.js";

let fetchMock;
let plans;
let passes;

const ok = (data, status = 200) => Response.json(data, { status });

beforeEach(() => {
  plans = [];
  passes = [{
    id: 20,
    ownerUserId: 7,
    ownerName: "Khách thử nghiệm",
    ownerEmail: "customer@example.test",
    vehicleId: 3,
    plateNumber: "51A-12345",
    planId: 10,
    planName: "Gói tháng",
    planVersion: 1,
    lotId: 1,
    lotName: "Bãi Trung Tâm",
    startsAtUtc: "2026-12-01T00:00:00Z",
    endsAtUtc: "2026-12-31T00:00:00Z",
    status: "ACTIVE",
    priceAmount: 800000,
    currency: "VND",
  }];
  setAuthSession({
    accessToken: "test-admin-token",
    userProfile: { id: 1, username: "admin", role: "ADMIN" },
  });
  fetchMock = vi.fn(async (input, options = {}) => {
    const url = new URL(input, "http://localhost");
    const body = options.body ? JSON.parse(options.body) : null;
    if (url.pathname === "/api/v1/parking-lots") {
      return ok({ data: { items: [{ id: 1, name: "Bãi Trung Tâm", isActive: true }], totalPages: 1 } });
    }
    if (url.pathname === "/api/v1/admin/subscription-plans") {
      return ok({ count: plans.length, data: plans });
    }
    if (url.pathname === "/api/v1/admin/parking-passes") {
      const filtered = passes.filter((pass) =>
        (!url.searchParams.get("status") || pass.status === url.searchParams.get("status")) &&
        (!url.searchParams.get("lotId") || String(pass.lotId) === url.searchParams.get("lotId")),
      );
      return ok({ data: { items: filtered, totalCount: filtered.length, page: 1, pageSize: 20, totalPages: 1 } });
    }
    if (url.pathname === "/api/v1/subscription-plans" && options.method === "POST") {
      plans.push({
        ...body,
        id: 10,
        code: body.code.toUpperCase(),
        version: 1,
        currency: "VND",
        effectiveFromUtc: new Date().toISOString(),
        effectiveToUtc: null,
        status: "DRAFT",
        lotName: "Bãi Trung Tâm",
      });
      return ok({ data: plans[0] }, 201);
    }
    if (url.pathname === "/api/v1/subscription-plans/10/approve" && options.method === "POST") {
      plans[0].status = "APPROVED";
      return ok({ data: plans[0] });
    }
    if (url.pathname === "/api/v1/subscription-plans/10/retire" && options.method === "POST") {
      plans[0].status = "RETIRED";
      return ok({ data: plans[0] });
    }
    if (url.pathname === "/api/v1/parking-passes/20/suspend" && options.method === "POST") {
      passes[0].status = "SUSPENDED";
      return ok({ data: { id: 20, status: "SUSPENDED" } });
    }
    return Response.json({ message: `Unmocked ${url.pathname}` }, { status: 404 });
  });
  vi.stubGlobal("fetch", fetchMock);
});

afterEach(() => {
  clearAuthSession();
  vi.unstubAllGlobals();
});

it("creates and approves a plan, then suspends an issued pass", async () => {
  const user = userEvent.setup();
  render(
    <MemoryRouter initialEntries={["/admin/monthly-passes"]} future={{ v7_startTransition: true, v7_relativeSplatPath: true }}>
      <AdminMonthlyPasses />
    </MemoryRouter>,
  );

  await user.type(await screen.findByLabelText("Mã gói"), "m1");
  await user.type(screen.getByLabelText("Tên gói"), "Gói tháng");
  await user.selectOptions(screen.getByLabelText("Bãi đỗ"), "1");
  await user.selectOptions(screen.getByLabelText("Thời hạn gói (tháng)"), "3");
  await user.type(screen.getByLabelText("Giá trọn gói (VND)"), "800000");
  await user.click(screen.getByRole("button", { name: "Tạo gói chờ duyệt" }));

  await screen.findByRole("button", { name: "Duyệt gói" });
  const createRequest = fetchMock.mock.calls.find(([url, options]) =>
    String(url).endsWith("/subscription-plans") && options.method === "POST",
  );
  expect(JSON.parse(createRequest[1].body)).toEqual({
    code: "m1",
    name: "Gói tháng",
    lotId: 1,
    termMonths: 3,
    priceAmount: 800000,
  });

  await user.click(screen.getByRole("button", { name: "Duyệt gói" }));
  await waitFor(() => expect(plans[0].status).toBe("APPROVED"));
  expect(fetchMock.mock.calls.some(([url]) => String(url).endsWith("/subscription-plans/10/approve"))).toBe(true);

  await user.click(screen.getByRole("button", { name: "Ngừng bán" }));
  expect(screen.getByRole("dialog", { name: /Ngừng bán gói Gói tháng/ })).toBeTruthy();
  expect(screen.getByText(/Giao dịch đang chờ thanh toán và thẻ đã phát hành không bị ảnh hưởng/)).toBeTruthy();
  await user.click(screen.getByRole("button", { name: "Xác nhận ngừng bán" }));
  await waitFor(() => expect(plans[0].status).toBe("RETIRED"));
  expect(fetchMock.mock.calls.some(([url]) => String(url).endsWith("/subscription-plans/10/retire"))).toBe(true);

  await user.click(screen.getByRole("tab", { name: "Thẻ đã phát hành" }));
  await screen.findByText("51A-12345");
  await user.click(await screen.findByRole("button", { name: "Tạm khóa" }));
  await user.type(screen.getByLabelText("Lý do tạm khóa"), "Yêu cầu của khách");
  await user.click(screen.getByRole("button", { name: "Xác nhận tạm khóa" }));

  await waitFor(() => expect(passes[0].status).toBe("SUSPENDED"));
  const suspendRequest = fetchMock.mock.calls.find(([url]) => String(url).endsWith("/parking-passes/20/suspend"));
  expect(JSON.parse(suspendRequest[1].body)).toEqual({ reason: "Yêu cầu của khách" });
});
