import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import ShiftManagement from "./ShiftManagement.jsx";

let fetchMock;
let shifts;
const staff = [
  { userId: 7, userFullName: "Nguyễn Văn A" },
  { userId: 8, userFullName: "Trần Thị B" },
];

const shift = (id, businessDate, code, status = "PLANNED", assignments = []) => ({
  id, lotId: 1, businessDate, code, status, version: 1, assignments,
});
const assignment = (id, staffId, dutyCode = "GATE", staffName = null) => ({ id, staffId, dutyCode, staffName });

function installFetch() {
  fetchMock = vi.fn(async (url, options = {}) => {
    const path = String(url);
    const method = options.method || "GET";
    if (path.endsWith("/v1/staff-assignments/my-lots")) return Response.json({ data: [{ lotId: 1, lotName: "Bãi Trung Tâm" }] });
    if (path.includes("/operations/shifts/workspace")) return Response.json({ data: { shifts, staff } });
    if (method === "POST" && /\/operations\/shifts$/.test(path)) return Response.json({ message: "OK", data: { id: "new-shift" } });
    if (method === "DELETE" || method === "POST") return Response.json({ message: "OK", data: {} });
    return Response.json({ data: [] });
  });
  vi.stubGlobal("fetch", fetchMock);
}

const calls = (method) => fetchMock.mock.calls.filter(([, options]) => (options?.method || "GET") === method);
// Hàng ca và cột ngày của bảng lịch tuần (cột 0 = thứ Hai).
const cell = (rowLabel, dayIndex) =>
  screen.getByText(rowLabel, { selector: "strong" }).closest("tr").querySelectorAll(".shift-slot")[dayIndex];

async function setClock(iso) {
  vi.useFakeTimers({ toFake: ["Date"] });
  vi.setSystemTime(new Date(iso));
}

beforeEach(() => {
  shifts = [];
  installFetch();
});

afterEach(() => {
  vi.useRealTimers();
  vi.unstubAllGlobals();
});

describe("Shift management", () => {
  // 02/12/2026 10:00 giờ Việt Nam (thứ Tư). Tuần hiện tại: 30/11 - 06/12.
  const NOW = "2026-12-02T03:00:00Z";

  it("loads only the visible week and shows staff names instead of ids", async () => {
    await setClock(NOW);
    shifts = [shift("s1", "2026-12-03", "MORNING", "PLANNED", [assignment("a1", 7, "BOTH", "Nguyễn Văn A")])];
    render(<ShiftManagement />);

    await screen.findByText(/Nguyễn Văn A/);
    const workspaceUrl = fetchMock.mock.calls.map(([url]) => String(url)).find((url) => url.includes("/shifts/workspace"));
    expect(workspaceUrl).toContain("lotId=1");
    expect(workspaceUrl).toContain("from=2026-11-30");
    expect(workspaceUrl).toContain("to=2026-12-06");
    expect(screen.queryByText(/NV #7/)).toBeNull();
    expect(screen.getByText(/Cổng & khu vực/)).toBeTruthy();
  });

  it("falls back to the roster name when the shift has no staff name", async () => {
    await setClock(NOW);
    shifts = [shift("s1", "2026-12-03", "MORNING", "PLANNED", [assignment("a1", 8, "SLOT_VERIFIER")])];
    render(<ShiftManagement />);
    await screen.findByText(/Trần Thị B/);
  });

  it("reloads the schedule when moving to another week", async () => {
    await setClock(NOW);
    const user = userEvent.setup({ advanceTimers: () => {} });
    render(<ShiftManagement />);
    await screen.findByText("Ca sáng", { selector: "strong" });

    await user.click(screen.getByTitle("Tuần sau"));
    await waitFor(() => {
      const urls = fetchMock.mock.calls.map(([url]) => String(url)).filter((url) => url.includes("/shifts/workspace"));
      expect(urls.some((url) => url.includes("from=2026-12-07") && url.includes("to=2026-12-13"))).toBe(true);
    });
  });

  it("locks a shift that already ended: view only, no assignment form", async () => {
    await setClock(NOW);
    const user = userEvent.setup({ advanceTimers: () => {} });
    render(<ShiftManagement />);
    await screen.findByText("Ca sáng", { selector: "strong" });

    await user.click(cell("Ca sáng", 0)); // thứ Hai 30/11, đã qua
    expect(await screen.findByText(/Ca này đã kết thúc, chỉ xem thông tin/)).toBeTruthy();
    expect(screen.queryByRole("button", { name: "Xác nhận phân công" })).toBeNull();
  });

  it("treats last night's shift as still running at 03:00", async () => {
    await setClock("2026-12-01T20:00:00Z"); // 03:00 sáng 02/12 giờ VN
    shifts = [shift("n1", "2026-12-01", "NIGHT", "IN_PROGRESS", [assignment("a1", 7, "GATE", "Nguyễn Văn A")])];
    const user = userEvent.setup({ advanceTimers: () => {} });
    render(<ShiftManagement />);
    await screen.findByText(/Nguyễn Văn A/);

    expect(within(cell("Ca đêm", 1)).getByText("Đang trực")).toBeTruthy(); // thứ Ba 01/12
    await user.click(cell("Ca đêm", 1));
    expect(await screen.findByRole("button", { name: "Chốt ca" })).toBeTruthy();
  });

  it("shows an in-progress shift past its hours as not yet closed", async () => {
    await setClock("2026-12-02T07:00:00Z"); // 14:00 VN, ca sáng đã hết giờ
    shifts = [shift("m1", "2026-12-02", "MORNING", "IN_PROGRESS", [assignment("a1", 7, "GATE", "Nguyễn Văn A")])];
    render(<ShiftManagement />);
    await screen.findByText(/Nguyễn Văn A/);
    expect(within(cell("Ca sáng", 2)).getByText("Hết giờ, chưa chốt")).toBeTruthy();
  });

  it("does not allow starting a shift before its hours", async () => {
    await setClock(NOW);
    shifts = [shift("s1", "2026-12-02", "AFTERNOON", "PLANNED", [assignment("a1", 7, "GATE", "Nguyễn Văn A")])];
    const user = userEvent.setup({ advanceTimers: () => {} });
    render(<ShiftManagement />);
    await screen.findByText(/Nguyễn Văn A/);

    await user.click(cell("Ca chiều", 2));
    const start = await screen.findByRole("button", { name: /Bắt đầu ca/ });
    expect(start.disabled).toBe(true);
    expect(start.textContent).toContain("chưa đến giờ");
    expect(calls("POST").some(([url]) => String(url).endsWith("/start"))).toBe(false);
  });

  it("starts a shift that is inside its hours", async () => {
    await setClock(NOW);
    shifts = [shift("s1", "2026-12-02", "MORNING", "PLANNED", [assignment("a1", 7, "GATE", "Nguyễn Văn A")])];
    const user = userEvent.setup({ advanceTimers: () => {} });
    render(<ShiftManagement />);
    await screen.findByText(/Nguyễn Văn A/);

    await user.click(cell("Ca sáng", 2));
    const start = await screen.findByRole("button", { name: "Bắt đầu ca" });
    expect(start.disabled).toBe(false);
    await user.click(start);
    await waitFor(() => expect(calls("POST").some(([url]) => String(url).endsWith("/shifts/s1/start"))).toBe(true));
  });

  it("assigns staff to a future shift without a fake floor field", async () => {
    await setClock(NOW);
    const user = userEvent.setup({ advanceTimers: () => {} });
    render(<ShiftManagement />);
    await screen.findByText("Ca chiều", { selector: "strong" });

    await user.click(cell("Ca chiều", 3)); // thứ Năm 03/12
    expect(screen.queryByText(/Phân công tại Tầng/)).toBeNull();
    await user.selectOptions(await screen.findByRole("combobox", { name: /Chọn nhân viên/ }), "7");
    await user.selectOptions(screen.getByRole("combobox", { name: /Nhiệm vụ trực/ }), "SLOT_VERIFIER");
    await user.click(screen.getByRole("button", { name: "Xác nhận phân công" }));

    await waitFor(() => expect(calls("POST").length).toBe(2));
    const [create, assign] = calls("POST");
    expect(String(create[0])).toMatch(/\/shifts$/);
    expect(JSON.parse(create[1].body)).toEqual({ lotId: 1, businessDate: "2026-12-03", shiftCode: "AFTERNOON" });
    expect(String(assign[0])).toMatch(/\/assignments$/);
    expect(JSON.parse(assign[1].body)).toEqual({ staffId: 7, dutyCode: "SLOT_VERIFIER" });
  });

  it("removes a staff member from a planned shift", async () => {
    await setClock(NOW);
    shifts = [shift("s1", "2026-12-03", "MORNING", "PLANNED", [
      assignment("a1", 7, "GATE", "Nguyễn Văn A"),
      assignment("a2", 8, "GATE", "Trần Thị B"),
    ])];
    const user = userEvent.setup({ advanceTimers: () => {} });
    render(<ShiftManagement />);
    await screen.findByText(/Nguyễn Văn A/);

    await user.click(cell("Ca sáng", 3));
    await user.click(await screen.findByRole("button", { name: "Gỡ Nguyễn Văn A khỏi ca" }));
    await waitFor(() => expect(calls("DELETE").length).toBe(1));
    expect(String(calls("DELETE")[0][0])).toMatch(/\/shifts\/s1\/assignments\/7$/);
  });

  it("asks for a reason before removing a clocked-in staff from a running shift", async () => {
    await setClock(NOW);
    shifts = [shift("s1", "2026-12-02", "MORNING", "IN_PROGRESS", [
      { ...assignment("a1", 7, "GATE", "Nguyễn Văn A"), status: "CLOCKED_IN" },
      { ...assignment("a2", 8, "GATE", "Trần Thị B"), status: "PENDING_RECONCILIATION" },
    ])];
    const user = userEvent.setup({ advanceTimers: () => {} });
    render(<ShiftManagement />);
    await screen.findByText(/Nguyễn Văn A/);

    await user.click(cell("Ca sáng", 2));
    expect(screen.queryByRole("button", { name: /^Gỡ Trần Thị B/ })).toBeNull();
    await user.click(await screen.findByRole("button", { name: /^Gỡ Nguyễn Văn A/ }));
    const confirm = await screen.findByRole("button", { name: "Xác nhận gỡ" });
    expect(confirm.disabled).toBe(true);
    await user.type(screen.getByPlaceholderText(/nghỉ ốm/), "Ốm giữa ca");
    await user.click(confirm);

    await waitFor(() => expect(calls("DELETE").length).toBe(1));
    expect(String(calls("DELETE")[0][0])).toContain("/shifts/s1/assignments/7?reason=");
  });

  it("recovers when POST /shifts returns 409 by looking up the existing shift and assigning staff", async () => {
    await setClock(NOW);
    const existingShift = shift("existing-fri-pm", "2026-12-04", "AFTERNOON", "PLANNED", []);
    fetchMock.mockImplementation(async (url, options = {}) => {
      const path = String(url);
      const method = options.method || "GET";
      if (path.endsWith("/v1/staff-assignments/my-lots")) return Response.json({ data: [{ lotId: 1, lotName: "Bãi Trung Tâm" }] });
      if (path.includes("/operations/shifts/workspace")) {
        const resultShifts = path.includes("from=2026-12-04") ? [existingShift] : [];
        return Response.json({ data: { shifts: resultShifts, staff } });
      }
      if (method === "POST" && /\/operations\/shifts$/.test(path)) {
        return Response.json({ message: "Ca này đã tồn tại cho bãi và ngày nghiệp vụ đã chọn." }, { status: 409 });
      }
      if (method === "POST") return Response.json({ message: "OK", data: {} });
      return Response.json({ data: [] });
    });

    const user = userEvent.setup({ advanceTimers: () => {} });
    render(<ShiftManagement />);
    await screen.findByText("Ca chiều", { selector: "strong" });

    await user.click(cell("Ca chiều", 4)); // thứ Sáu 04/12
    await user.selectOptions(await screen.findByRole("combobox", { name: /Chọn nhân viên/ }), "7");
    await user.type(screen.getByPlaceholderText(/Nhập ghi chú phân công/), "Trực cổng chính");
    await user.click(screen.getByRole("button", { name: "Xác nhận phân công" }));

    await waitFor(() => expect(calls("POST").length).toBe(2));
    const [create, assign] = calls("POST");
    expect(String(create[0])).toMatch(/\/shifts$/);
    expect(String(assign[0])).toMatch(/\/shifts\/existing-fri-pm\/assignments$/);
    expect(JSON.parse(assign[1].body)).toEqual({ staffId: 7, dutyCode: "GATE", note: "Trực cổng chính" });
    expect(await screen.findByText(/Đã phân công nhân viên vào Ca chiều thành công/)).toBeTruthy();
  });
});
