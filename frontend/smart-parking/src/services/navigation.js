export const dashboardPaths = {
  ADMIN: "/admin",
  MANAGER: "/manager",
  STAFF: "/staff",
  USER: "/customer",
};
export const dashboardPath = (role) => dashboardPaths[role] || "/";
export const roleNavigation = {
  ADMIN: [
    ["/admin", "Tổng quan"],
    ["/admin/parking-settings", "Quản lý bãi xe"],
    ["/admin/people", "Tài khoản"],
    ["/admin/audit-logs", "Audit log"],
    ["/parking", "3D"],
    ["/admin/parking-settings?view=tickets", "Xử lý vé"],
  ],
  MANAGER: [
    ["/manager", "Tổng quan"],
    ["/manager/revenue", "Doanh thu"],
    ["/parking", "3D"],
    ["/parking/slots", "Quản lý ô đỗ"],
    ["/manager?view=sessions", "Xe đang gửi"],
    ["/manager/shifts", "Quản lý ca"],
  ],
  STAFF: [
    ["/parking", "3D"],
    ["/staff?view=entry", "Xe vào vãng lai"],
    ["/staff?view=bookings", "Xe đặt qua web"],
    ["/staff?view=exit", "Xe ra"],
  ],
  USER: [
    ["/parking", "3D"],
    ["/customer", "Bãi đỗ"],
    ["/customer/sessions", "Phiên gửi xe"],
    ["/customer/my-tickets", "Vé của tôi"],
    ["/customer/monthly-pass", "Vé tháng"],
    ["/customer/profile", "Xe của tôi"],
  ],
};

export function navigationForRole(role) {
  const normalizedRole = String(role || "").trim().toUpperCase();
  return roleNavigation[normalizedRole] || [["/parking", "3D"]];
}

export function staffLocation(view, step) {
  const legacy = {
    verify: { view: "entry", step: "verify" },
    dispatches: { view: "entry", step: "dispatches" },
    sessions: { view: "exit", step: "sessions" },
  };
  if (legacy[view]) return legacy[view];
  if (view === "bookings") return { view, step: "" };
  if (view === "exit")
    return { view, step: step === "sessions" ? "sessions" : "gate" };
  return {
    view: "entry",
    step: ["verify", "dispatches"].includes(step) ? step : "gate",
  };
}

export function navIsActive(target, pathname, search) {
  const [path, query = ""] = target.split("?");
  if (path !== pathname) return false;
  const current = new URLSearchParams(search).get("view");
  const expected = new URLSearchParams(query).get("view");
  if (path === "/staff") return (current || "entry") === expected;
  if (path === "/manager")
    return (current || "overview") === (expected || "overview");
  if (path === "/admin/people")
    return (current || "users") === (expected || "users");
  if (path === "/admin/parking-settings")
    return (current || "floors") === (expected || "floors");
  return true;
}
