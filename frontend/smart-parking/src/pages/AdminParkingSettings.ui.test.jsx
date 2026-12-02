import { beforeEach, afterEach, expect, it, vi } from "vitest";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, useLocation } from "react-router-dom";
import AdminParkingSettings from "./AdminParkingSettings.jsx";
import AdminPolicies from "./AdminPolicies.jsx";
import { setAuthSession, clearAuthSession } from "../services/authSession.js";

let fetchMock;
let rejectPolicy;
let rejectZone;
beforeEach(() => {
  rejectPolicy = false;
  rejectZone = false;
  localStorage.clear();
  setAuthSession({ accessToken: "test-admin-token", userProfile: { id: 1, username: "admin", role: "ADMIN" } });
  fetchMock = vi.fn(async (input, options = {}) => {
    const path = new URL(input, "http://localhost").pathname;
    const result = data => Response.json({ data });
    if (path.endsWith("/parking-lots")) return result({ items: [{ id: 1, name: "Bãi A" }, { id: 2, name: "Bãi B" }], totalPages: 1 });
    if (path.endsWith("/zones")) return options.method === "POST" ? (rejectZone ? Response.json({ message: "Tên hoặc số tầng đã tồn tại trong bãi." }, { status: 409 }) : result({ id: 3 })) : result([
      { id: 1, code: "BT", name: "Khu A", type: "TRANSIENT", layout: "INSIDE", isActive: true, floorIds: [1] },
      { id: 2, code: "VT", name: "Khu B", type: "FIXED", layout: "EXTERNAL", isActive: true, floorIds: [2] },
    ]);
    if (path.endsWith("/zones/2") && options.method === "PUT") return result({ id: 2 });
    if (path.endsWith("/layout")) return result({ floors: [
      { id: 1, name: "Tầng 1", floorNumber: 1, zoneId: 1, isActive: true },
      { id: 2, name: "Tầng 2", floorNumber: 2, zoneId: 2, isActive: true },
      { id: 3, name: "Tầng 3", floorNumber: 3, zoneId: null, isActive: true },
    ], slots: [] });
    if (path.endsWith("/policies")) {
      if (options.method === "POST") return rejectPolicy
        ? Response.json({ message: "Không thể lưu chính sách." }, { status: 400 })
        : result({ id: 10 });
      return result([]);
    }
    throw new Error(`Unmocked ${path}`);
  });
  vi.stubGlobal("fetch", fetchMock);
});
afterEach(() => { clearAuthSession(); vi.unstubAllGlobals(); });
function CurrentSearch() { return <output data-testid="current-search">{useLocation().search}</output>; }
function mount(path = "/admin/parking-settings") { render(<MemoryRouter initialEntries={[path]} future={{ v7_startTransition: true, v7_relativeSplatPath: true }}><AdminParkingSettings /><CurrentSearch /></MemoryRouter>); }
function mountPolicies(path = "/admin/policies") { render(<MemoryRouter initialEntries={[path]} future={{ v7_startTransition: true, v7_relativeSplatPath: true }}><AdminPolicies /></MemoryRouter>); }

it("pre-populates default parking policies and saves customized values", async () => {
  const user = userEvent.setup();
  mountPolicies();
  const earlyInput = await screen.findByLabelText(/Thời lượng xe đặt trước tới sớm \(phút\)/);
  await waitFor(() => expect(earlyInput.closest("fieldset").disabled).toBe(false));
  expect(earlyInput.value).toBe("15");
  const lateInput = screen.getByLabelText(/Thời lượng xe đặt trước tới trễ tối đa \(phút\)/);
  expect(lateInput.value).toBe("10");
  const wrongSlotInput = screen.getByLabelText(/Tiền phạt \/ phụ phí điều phối khi xe đậu sai chỗ quy định \(VNĐ\)/);
  expect(wrongSlotInput.value).toBe("50000");

  await user.clear(lateInput);
  await user.type(lateInput, "20");
  await user.click(screen.getByRole("button", { name: /Lưu & Áp dụng chính sách/ }));
  await screen.findByText(/Đã lưu và ban hành chính sách vận hành/);

  const write = fetchMock.mock.calls.find(([url, o]) => url.endsWith("/policies") && o.method === "POST");
  expect(JSON.parse(write[1].body)).toMatchObject({
    approve: true,
    earlyArrivalMinutes: 15,
    lateArrivalMinutes: 20,
    holdMinutes: 15,
    cancellationNoticeMinutes: 30,
  });
});

it("displays server error if saving policy fails", async () => {
  rejectPolicy = true;
  const user = userEvent.setup();
  mountPolicies();
  const earlyInput = await screen.findByLabelText(/Thời lượng xe đặt trước tới sớm \(phút\)/);
  await waitFor(() => expect(earlyInput.closest("fieldset").disabled).toBe(false));
  await user.click(screen.getByRole("button", { name: /Lưu & Áp dụng chính sách/ }));
  await screen.findByText("Không thể lưu chính sách.");
});

it("shows only the selected settings function and retains drafts between tabs", async () => {
  const user = userEvent.setup(); mount("/admin/parking-settings?view=zones");
  const name = await screen.findByLabelText("Tên khu");
  await waitFor(() => expect(name.closest("fieldset").disabled).toBe(false));
  expect(screen.getAllByRole("tab").map(tab => tab.textContent)).toEqual(["Tầng", "Khu vực", "Ô đỗ"]);
  expect(screen.getAllByRole("tabpanel")).toHaveLength(1);
  expect(screen.queryByLabelText("Bố cục")).toBeNull();
  expect(within(screen.getByLabelText("Loại khu")).getAllByRole("option").map(option => option.textContent)).toEqual(["Bình thường", "Vé tháng"]);
  expect(screen.queryByLabelText("Mã vé")).toBeNull();
  await user.type(name, "Khu vé tháng mới");
  for (const [tab, heading] of [["Tầng", "Quản lý tầng"], ["Ô đỗ", "Quản lý ô đỗ"]]) {
    await user.click(screen.getByRole("tab", { name: tab, exact: true }));
    expect(screen.getByRole("heading", { name: heading, level: 2 })).toBeTruthy();
    expect(screen.queryByLabelText("Tên khu")).toBeNull();
  }
  await user.click(screen.getByRole("tab", { name: "Khu vực" }));
  expect(screen.getByLabelText("Tên khu").value).toBe("Khu vé tháng mới");
});

it("saves monthly zones with the compatible API type and preserves hidden layout on edit", async () => {
  const user = userEvent.setup(); mount("/admin/parking-settings?view=zones");
  expect(screen.getByTestId("current-search").textContent).toBe("?view=zones");
  const code = await screen.findByLabelText("Mã khu");
  await waitFor(() => expect(code.closest("fieldset").disabled).toBe(false));
  await user.type(code, "VT2");
  await user.type(screen.getByLabelText("Tên khu"), "Khu vé tháng");
  await user.selectOptions(screen.getByLabelText("Loại khu"), "FIXED");
  await user.click(screen.getByRole("checkbox", { name: "Tầng 3" }));
  await user.click(screen.getByRole("button", { name: "Lưu khu" }));
  await screen.findByText("Đã lưu vào máy chủ.");
  const create = fetchMock.mock.calls.find(([url, options]) => url.endsWith("/zones") && options.method === "POST");
  expect(JSON.parse(create[1].body)).toMatchObject({ code: "VT2", name: "Khu vé tháng", type: "FIXED", layout: "INSIDE", floorIds: [3], newFloor: null });

  await user.click(await screen.findByRole("button", { name: /VT · Khu B/ }));
  expect(screen.getByLabelText("Loại khu").value).toBe("FIXED");
  expect(screen.queryByText("EXTERNAL")).toBeNull();
  await user.clear(screen.getByLabelText("Tên khu"));
  await user.type(screen.getByLabelText("Tên khu"), "Khu vé tháng B");
  await user.click(screen.getByRole("button", { name: "Lưu khu" }));
  await waitFor(() => expect(fetchMock.mock.calls.some(([url, options]) => url.endsWith("/zones/2") && options.method === "PUT")).toBe(true));
  const update = fetchMock.mock.calls.find(([url, options]) => url.endsWith("/zones/2") && options.method === "PUT");
  expect(JSON.parse(update[1].body)).toMatchObject({ name: "Khu vé tháng B", type: "FIXED", layout: "EXTERNAL", floorIds: [2] });
});

it("requires a floor and submits a new floor with the zone in one request", async () => {
  const user = userEvent.setup(); mount("/admin/parking-settings?view=zones");
  const code = await screen.findByLabelText("Mã khu");
  await waitFor(() => expect(code.closest("fieldset").disabled).toBe(false));
  expect(screen.getByRole("button", { name: "Lưu khu" }).disabled).toBe(true);
  expect(screen.getByRole("checkbox", { name: /Tầng 1 · Đã thuộc khu BT/ }).disabled).toBe(true);
  expect(screen.getByRole("button", { name: /BT · Khu A/ }).textContent).toContain("Tầng: Tầng 1");
  await user.type(code, "VT3");
  await user.type(screen.getByLabelText("Tên khu"), "Khu vé tháng mới");
  await user.click(screen.getByRole("checkbox", { name: "Tạo tầng mới cho khu" }));
  await user.type(screen.getByLabelText("Tên tầng mới"), "Tầng 4");
  await user.type(screen.getByLabelText("Số tầng mới"), "4");
  await user.click(screen.getByRole("button", { name: "Lưu khu" }));
  await screen.findByText("Đã lưu vào máy chủ.");
  const writes = fetchMock.mock.calls.filter(([, options]) => options.method === "POST");
  expect(writes).toHaveLength(1);
  expect(JSON.parse(writes[0][1].body)).toMatchObject({ code: "VT3", floorIds: [], newFloor: { name: "Tầng 4", floorNumber: 4 } });
});

it("keeps both zone and floor drafts when the server rejects the floor", async () => {
  rejectZone = true;
  const user = userEvent.setup(); mount("/admin/parking-settings?view=zones");
  const code = await screen.findByLabelText("Mã khu");
  await waitFor(() => expect(code.closest("fieldset").disabled).toBe(false));
  await user.type(code, "VT3");
  await user.type(screen.getByLabelText("Tên khu"), "Khu mới");
  await user.click(screen.getByRole("checkbox", { name: "Tạo tầng mới cho khu" }));
  await user.type(screen.getByLabelText("Tên tầng mới"), "Tầng 1");
  await user.type(screen.getByLabelText("Số tầng mới"), "1");
  await user.click(screen.getByRole("button", { name: "Lưu khu" }));
  await screen.findByText("Tên hoặc số tầng đã tồn tại trong bãi.");
  expect(screen.getByLabelText("Tên khu").value).toBe("Khu mới");
  expect(screen.getByLabelText("Tên tầng mới").value).toBe("Tầng 1");
  expect(screen.queryByText("Đã lưu vào máy chủ.")).toBeNull();
});

it("opens linked tabs and supports keyboard navigation", async () => {
  const user = userEvent.setup(); mount("/admin/parking-settings?view=slots");
  const slotsTab = await screen.findByRole("tab", { name: "Ô đỗ" });
  expect(slotsTab.getAttribute("aria-selected")).toBe("true");
  expect(screen.getByRole("tabpanel").getAttribute("aria-labelledby")).toBe(slotsTab.id);
  slotsTab.focus();
  await user.keyboard("{ArrowRight}");
  expect(screen.getByRole("tab", { name: "Tầng" })).toBe(document.activeElement);
  await user.keyboard("{Home}");
  expect(screen.getByRole("tab", { name: "Tầng" })).toBe(document.activeElement);
  await user.keyboard("{End}");
  expect(screen.getByRole("tab", { name: "Ô đỗ" }).getAttribute("aria-selected")).toBe("true");
});

it("redirects the removed ticket settings bookmark to floor settings", async () => {
  mount("/admin/parking-settings?view=tickets");
  expect(await screen.findByRole("heading", { name: "Quản lý tầng", level: 2 })).toBeTruthy();
  await waitFor(() => expect(screen.getByTestId("current-search").textContent).toBe("?view=floors"));
  expect(screen.queryByRole("tab", { name: "Xử lý vé" })).toBeNull();
});
