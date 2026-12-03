import { useEffect, useRef, useState, useSyncExternalStore } from "react";
import { Link, useLocation } from "react-router-dom";
import AnchorLink from "./AnchorLink.jsx";
import { apiRequest } from "../services/api.js";
import { staffApi } from "../services/staffApi.js";
import { staffDutiesOf, staffNavigationFor } from "../services/staffDuty.js";
import { loadNotifications } from "../services/notifications.js";
import {
  dashboardPath,
  navigationForRole,
  navIsActive,
} from "../services/navigation.js";
import {
  clearAuthSession,
  getAuthSession,
  subscribeAuthSession,
  updateAuthProfile,
} from "../services/authSession.js";
export function Logo({ small = false }) {
  return (
    <span className={small ? "logo logo--small" : "logo"}>
      <span className="logo__mark"><b>P</b><i aria-hidden="true" /></span>
      <span className="logo__text">Smart Parking</span>
    </span>
  );
}

function NavIcon({ target }) {
  const path = target.split("?")[0];
  const common = {
    width: 18,
    height: 18,
    viewBox: "0 0 24 24",
    fill: "none",
    stroke: "currentColor",
    strokeWidth: 1.8,
    strokeLinecap: "round",
    strokeLinejoin: "round",
    "aria-hidden": true,
  };
  if (path === "/parking") return <svg {...common}><path d="M4 17V9l8-4 8 4v8"/><path d="M7 17v-5h10v5M3 20h18"/><path d="M9 15h6"/></svg>;
  if (path.includes("people")) return <svg {...common}><path d="M16 21v-2a4 4 0 0 0-4-4H6a4 4 0 0 0-4 4v2"/><circle cx="9" cy="7" r="4"/><path d="M22 21v-2a4 4 0 0 0-3-3.87M16 3.13a4 4 0 0 1 0 7.75"/></svg>;
  if (path.includes("audit")) return <svg {...common}><path d="M9 11l3 3L22 4"/><path d="M21 12v7a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h11"/></svg>;
  if (path.includes("monthly-pass")) return <svg {...common}><path d="M4 5h16v14H4z"/><path d="M8 9h8M8 13h5M8 17h3"/></svg>;
  if (path.includes("revenue")) return <svg {...common}><path d="M3 3v18h18"/><path d="M7 16l4-5 4 3 5-7"/></svg>;
  if (path.includes("shift")) return <svg {...common}><rect x="3" y="5" width="18" height="16" rx="2"/><path d="M16 3v4M8 3v4M3 10h18"/></svg>;
  if (path.includes("ticket")) return <svg {...common}><path d="M3 9a2 2 0 0 0 0 4v4a2 2 0 0 0 2 2h14a2 2 0 0 0 2-2v-4a2 2 0 0 0 0-4V7a2 2 0 0 0-2-2H5a2 2 0 0 0-2 2z"/><path d="M13 5v2M13 11v2M13 17v2"/></svg>;
  if (path.includes("profile")) return <svg {...common}><circle cx="12" cy="8" r="4"/><path d="M4 21a8 8 0 0 1 16 0"/></svg>;
  if (path.includes("session") || target.includes("view=sessions")) return <svg {...common}><circle cx="12" cy="12" r="9"/><path d="M12 7v5l3 2"/></svg>;
  if (path.includes("settings") || path.includes("slots")) return <svg {...common}><path d="M4 6h16M4 12h16M4 18h16"/><circle cx="8" cy="6" r="2"/><circle cx="16" cy="12" r="2"/><circle cx="10" cy="18" r="2"/></svg>;
  return <svg {...common}><rect x="3" y="3" width="7" height="7" rx="1"/><rect x="14" y="3" width="7" height="7" rx="1"/><rect x="3" y="14" width="7" height="7" rx="1"/><rect x="14" y="14" width="7" height="7" rx="1"/></svg>;
}
export default function Header({ workspace = false }) {
  const headerRef = useRef(null);
  useEffect(() => {
    const updateHeight = () => {
      const height = headerRef.current?.getBoundingClientRect().height;
      if (height)
        document.documentElement.style.setProperty(
          "--site-header-height",
          `${height}px`,
        );
    };
    updateHeight();
    const observer =
      typeof ResizeObserver !== "undefined"
        ? new ResizeObserver(updateHeight)
        : null;
    if (headerRef.current) observer?.observe(headerRef.current);
    return () => {
      observer?.disconnect();
      document.documentElement.style.removeProperty("--site-header-height");
    };
  }, []);
  const { pathname, search } = useLocation();
  const session = useSyncExternalStore(
    subscribeAuthSession,
    getAuthSession,
    getAuthSession,
  );
  const [busy, setBusy] = useState(false);
  const [theme, setTheme] = useState(() => {
    try {
      const saved = localStorage.getItem("smart-parking-theme");
      if (saved === "light" || saved === "dark") return saved;
    } catch {}
    return window.matchMedia?.("(prefers-color-scheme: dark)").matches ? "dark" : "light";
  });
  const [error, setError] = useState("");
  const [profileOpen, setProfileOpen] = useState(false);
  const [notificationOpen, setNotificationOpen] = useState(false);
  const [notifications, setNotifications] = useState([]);
  const [notificationReadIds, setNotificationReadIds] = useState(() => new Set());
  const [mobileNavOpen, setMobileNavOpen] = useState(false);
  const [accountModalOpen, setAccountModalOpen] = useState(false);
  const [accountDetails, setAccountDetails] = useState(null);
  const [accountAssignedLots, setAccountAssignedLots] = useState([]);
  const [accountLotsLoading, setAccountLotsLoading] = useState(false);
  const [accountLoading, setAccountLoading] = useState(false);
  const [accountSaving, setAccountSaving] = useState(false);
  const [accountError, setAccountError] = useState("");
  const [accountNotice, setAccountNotice] = useState("");
  const [accountForm, setAccountForm] = useState({
    fullName: "",
    email: "",
    phoneNumber: "",
  });
  const profileRef = useRef(null);
  const notificationRef = useRef(null);
  const role = String(session?.userProfile?.role || "").trim().toUpperCase();
  const userId = session?.userProfile.id;
  const notificationReadStorageKey = `smart-parking.notification-read.${userId || "guest"}.${role || "none"}`;
  const canEditProfile = role === "ADMIN" || role === "MANAGER" || role === "USER";
  const displayName = session?.userProfile?.fullName || session?.userProfile?.username || "Tài khoản";
  const avatarInitial = displayName.trim().charAt(0).toUpperCase() || "U";

  useEffect(() => {
    document.documentElement.dataset.theme = theme;
    document.documentElement.style.colorScheme = theme;
    document.querySelector('meta[name="theme-color"]')?.setAttribute("content", theme === "dark" ? "#0c1119" : "#f7f9fa");
    try { localStorage.setItem("smart-parking-theme", theme); } catch {}
  }, [theme]);

  useEffect(() => {
    try { setNotificationReadIds(new Set(JSON.parse(localStorage.getItem(notificationReadStorageKey) || "[]"))); }
    catch { setNotificationReadIds(new Set()); }
  }, [notificationReadStorageKey]);

  useEffect(() => {
    setProfileOpen(false);
    setNotificationOpen(false);
    setMobileNavOpen(false);
  }, [pathname, search]);

  useEffect(() => {
    if (!session?.userProfile?.role) {
      setNotifications([]);
      return undefined;
    }
    const controller = new AbortController();
    const load = () => loadNotifications(session.userProfile.role, controller.signal)
      .then((items) => { if (!controller.signal.aborted) setNotifications(Array.isArray(items) ? items : []); })
      .catch(() => { if (!controller.signal.aborted) setNotifications([]); });
    load();
    return () => controller.abort();
  }, [session?.userProfile?.role, session?.userProfile?.id]);

  useEffect(() => {
    if (!notificationOpen) return undefined;
    const handlePointerDown = (event) => {
      if (notificationRef.current && !notificationRef.current.contains(event.target)) setNotificationOpen(false);
    };
    document.addEventListener("mousedown", handlePointerDown);
    return () => document.removeEventListener("mousedown", handlePointerDown);
  }, [notificationOpen]);

  useEffect(() => {
    if (!mobileNavOpen) return undefined;
    const handleKeyDown = (event) => {
      if (event.key === "Escape") setMobileNavOpen(false);
    };
    document.addEventListener("keydown", handleKeyDown);
    return () => document.removeEventListener("keydown", handleKeyDown);
  }, [mobileNavOpen]);

  useEffect(() => {
    if (!profileOpen) return undefined;
    const handlePointerDown = (event) => {
      if (profileRef.current && !profileRef.current.contains(event.target)) {
        setProfileOpen(false);
      }
    };
    const handleKeyDown = (event) => {
      if (event.key === "Escape") setProfileOpen(false);
    };
    document.addEventListener("mousedown", handlePointerDown);
    document.addEventListener("keydown", handleKeyDown);
    return () => {
      document.removeEventListener("mousedown", handlePointerDown);
      document.removeEventListener("keydown", handleKeyDown);
    };
  }, [profileOpen]);

  useEffect(() => {
    if (!accountModalOpen || !session) return undefined;
    const controller = new AbortController();
    setAccountLoading(true);
    setAccountError("");
    setAccountNotice("");
    setAccountForm({
      fullName: session.userProfile?.fullName || "",
      email: session.userProfile?.email || "",
      phoneNumber: session.userProfile?.phoneNumber || session.userProfile?.phone || "",
    });
    apiRequest("/v1/users/me", { signal: controller.signal })
      .then((res) => {
        const data = res?.data || res;
        if (!controller.signal.aborted && data) {
          setAccountDetails(data);
          setAccountForm({
            fullName: data.fullName || "",
            email: data.email || "",
            phoneNumber: data.phoneNumber || data.phone || "",
          });
        }
      })
      .catch(() => {})
      .finally(() => {
        if (!controller.signal.aborted) setAccountLoading(false);
      });
    const handleKeyDown = (event) => {
      if (event.key === "Escape") setAccountModalOpen(false);
    };
    document.addEventListener("keydown", handleKeyDown);
    return () => {
      controller.abort();
      document.removeEventListener("keydown", handleKeyDown);
    };
  }, [accountModalOpen, session]);

  useEffect(() => {
    if (!accountModalOpen || !["MANAGER", "STAFF"].includes(role)) {
      setAccountAssignedLots([]);
      setAccountLotsLoading(false);
      return undefined;
    }
    const controller = new AbortController();
    setAccountLotsLoading(true);
    staffApi.assignedLots(controller.signal)
      .then((lots) => {
        if (!controller.signal.aborted) setAccountAssignedLots(Array.isArray(lots) ? lots : []);
      })
      .catch(() => {
        if (!controller.signal.aborted) setAccountAssignedLots([]);
      })
      .finally(() => {
        if (!controller.signal.aborted) setAccountLotsLoading(false);
      });
    return () => controller.abort();
  }, [accountModalOpen, role, userId]);

  async function saveAccountProfile(event) {
    event.preventDefault();
    if (!canEditProfile) return;
    const trimmedName = accountForm.fullName.trim();
    if (!trimmedName) {
      setAccountError("Họ và tên không được để trống.");
      return;
    }
    setAccountSaving(true);
    setAccountError("");
    setAccountNotice("");
    try {
      const res = await apiRequest("/v1/users/me", {
        method: "PUT",
        body: JSON.stringify({
          fullName: trimmedName,
          email: accountForm.email.trim() || undefined,
          phoneNumber: accountForm.phoneNumber.trim() || null,
        }),
      });
      const updated = res?.data || res;
      if (updated) {
        setAccountDetails(updated);
        setAccountForm({
          fullName: updated.fullName || "",
          email: updated.email || "",
          phoneNumber: updated.phoneNumber || updated.phone || "",
        });
        updateAuthProfile({
          ...session.userProfile,
          ...updated,
          phone: updated.phoneNumber || updated.phone || "",
        });
      }
      setAccountNotice(res?.message || "Đã cập nhật thông tin cá nhân thành công.");
    } catch (e) {
      setAccountError(e.message || "Không thể cập nhật thông tin cá nhân.");
    } finally {
      setAccountSaving(false);
    }
  }
  // Staff luôn thấy đủ menu; API nghiệp vụ mới quyết định quyền theo ca đang chạy.
  const [staffDuties, setStaffDuties] = useState(null);
  useEffect(() => {
    if (role !== "STAFF") { setStaffDuties(null); return undefined; }
    const controller = new AbortController();
    staffApi.assignedLots(controller.signal)
      .then((lots) => { if (!controller.signal.aborted) setStaffDuties(staffDutiesOf(Array.isArray(lots) ? lots : [])); })
      .catch(() => { if (!controller.signal.aborted) setStaffDuties([]); });
    return () => controller.abort();
  }, [role, userId]);
  const navItems = role === "STAFF"
    ? [["/parking", "3D"], ...staffNavigationFor(staffDuties || [])]
    : navigationForRole(role);
  const roleLabel = { ADMIN: "Quản trị viên", MANAGER: "Quản lý bãi", STAFF: "Nhân viên", USER: "Khách hàng" }[role] || "Khách tham quan";
  const assignedLotNames = [...new Set(accountAssignedLots.map((lot) => lot.lotName || lot.name).filter(Boolean))];
  const assignedLotLabel = accountLotsLoading
    ? "Đang tải…"
    : assignedLotNames.length ? assignedLotNames.join(", ") : "Chưa được phân công";
  const activePage = pathname === "/parking" ? "Bãi đỗ 3D" : navItems.find(([target]) => navIsActive(target, pathname, search))?.[1] || (pathname.startsWith("/parking") ? "Bãi đỗ 3D" : "Khu vực làm việc");
  const unreadNotifications = notifications.filter((item) => !notificationReadIds.has(String(item.id)));
  function markNotificationRead(id) {
    const key = String(id);
    setNotificationReadIds((current) => {
      if (current.has(key)) return current;
      const next = new Set(current);
      next.add(key);
      try { localStorage.setItem(notificationReadStorageKey, JSON.stringify([...next].slice(-300))); } catch { /* storage may be unavailable */ }
      return next;
    });
  }
  async function logout() {
    setBusy(true);
    setError("");
    try {
      await apiRequest("/v1/auth/logout", {
        method: "POST",
        body: JSON.stringify({ refreshToken: session.refreshToken }),
        skipAuth: true,
      });
      clearAuthSession();
    } catch (e) {
      setError(e.message);
    } finally {
      setBusy(false);
    }
  }
  return (
    <header className={`header ${workspace ? "header--workspace" : ""} ${session ? "" : "header--anonymous"}`} ref={headerRef}>
      <div className="container wrap header__inner">
        <a className="skip-link" href="#main-content">
          Bỏ qua điều hướng
        </a>
        <Link
          className="header__brand"
          to="/"
          aria-label="Smart-Parking - trang chủ"
        >
          <Logo />

        </Link>
        {workspace && <div className="header__context"><small>{roleLabel}</small><strong>{activePage}</strong></div>}
        <div className="header__actions">
          <button
            type="button"
            className="theme-toggle"
            aria-pressed={theme === "dark"}
            aria-label={theme === "dark" ? "Chuyển sang giao diện sáng" : "Chuyển sang giao diện tối"}
            title={theme === "dark" ? "Giao diện sáng" : "Giao diện tối"}
            onClick={() => setTheme((current) => current === "dark" ? "light" : "dark")}
          >
            {theme === "dark" ? "☀" : "☾"}
          </button>
          {session ? (
            <>
              {!workspace && (
                <Link className="btn btn--outline" to={dashboardPath(role)}>
                  Khu vực của tôi
                </Link>
              )}
              <div className="header__notifications" ref={notificationRef}>
                <button
                  type="button"
                  className={`header__notification-trigger ${notificationOpen ? "is-open" : ""}`}
                  onClick={() => setNotificationOpen((value) => !value)}
                  aria-label="Thông báo"
                  aria-expanded={notificationOpen}
                  aria-haspopup="menu"
                >
                  <svg aria-hidden="true" viewBox="0 0 24 24" width="18" height="18" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round"><path d="M18 8a6 6 0 0 0-12 0c0 7-3 7-3 9h18c0-2-3-2-3-9" /><path d="M10 21h4" /></svg>
                  {unreadNotifications.length > 0 && <b>{Math.min(unreadNotifications.length, 99)}</b>}
                </button>
                {notificationOpen && <div className="header__notification-popup" role="menu" aria-label="Thông báo">
                  <div className="header__notification-head"><strong>Thông báo</strong><small>{unreadNotifications.length} chưa đọc</small></div>
                  {notifications.length === 0 ? <p className="header__notification-empty">Chưa có thông báo mới.</p> : notifications.slice(0, 8).map((item) => <Link key={item.id} role="menuitem" className={`header__notification-item ${notificationReadIds.has(String(item.id)) ? "is-read" : "is-unread"}`} to={item.href || "#"} onClick={() => { markNotificationRead(item.id); setNotificationOpen(false); }}>
                    <span className="header__notification-item-title"><i aria-hidden="true" /><strong>{item.title}</strong></span><span>{item.body}</span>
                  </Link>)}
                </div>}
              </div>
              <div className="header__profile" ref={profileRef}>
                <button
                  type="button"
                  className={`header__profile-trigger ${profileOpen ? "is-open" : ""}`}
                  onClick={() => setProfileOpen((prev) => !prev)}
                  aria-expanded={profileOpen}
                  aria-haspopup="menu"
                >
                  <span className="header__profile-avatar" aria-hidden="true">
                    {avatarInitial}
                  </span>
                  <span className="header__profile-text">
                    <strong>{displayName}</strong>
                    <small>{roleLabel}</small>
                  </span>
                  <span className="header__profile-caret" aria-hidden="true">
                    <svg viewBox="0 0 16 16" width="14" height="14" fill="none" stroke="currentColor" strokeWidth="1.8"><path d="m4 6 4 4 4-4" /></svg>
                  </span>
                </button>
                {profileOpen && (
                  <div className="header__profile-popup" role="menu" aria-label="Menu tài khoản">
                    <div className="header__profile-summary">
                      <strong>{displayName}</strong>
                      <span className="header__profile-role">{roleLabel}</span>
                    </div>
                    <button
                      type="button"
                      className="header__profile-item"
                      role="menuitem"
                      onClick={() => {
                        setProfileOpen(false);
                        setAccountModalOpen(true);
                      }}
                    >
                      Thông tin cá nhân
                    </button>
                    <button
                      type="button"
                      className="header__profile-logout"
                      role="menuitem"
                      onClick={logout}
                      disabled={busy}
                    >
                      {busy ? "Đang đăng xuất…" : "Đăng xuất"}
                    </button>
                  </div>
                )}
              </div>
            </>
          ) : (
            <>
              <Link className="btn btn--outline" to="/register">
                Đăng ký
              </Link>
              <Link className="btn btn--primary" to="/login">
                Đăng nhập
              </Link>
            </>
          )}
          {error && (
            <p className="header__session-error" role="alert">
              {error}
            </p>
          )}
        </div>
        <button
          type="button"
          className={`header__mobile-toggle ${mobileNavOpen ? "is-open" : ""}`}
          aria-label={mobileNavOpen ? "Đóng menu điều hướng" : "Mở menu điều hướng"}
          aria-expanded={mobileNavOpen}
          aria-controls="header-mobile-nav"
          onClick={() => setMobileNavOpen((open) => !open)}
        >
          <span />
          <span />
          <span />
        </button>
        <nav
          id="header-mobile-nav"
          className={`header__nav ${mobileNavOpen ? "is-mobile-open" : ""}`}
          aria-label="Điều hướng chính"
          onClick={(event) => {
            if (event.target.closest("a")) setMobileNavOpen(false);
          }}
        >
          {session ? (
            navItems.map(([target, label]) => (
              <Link
                key={target}
                to={target}
                className={
                  [navIsActive(target, pathname, search) ? "is-active" : "", target === "/parking" ? "nav-3d" : ""].filter(Boolean).join(" ")
                }
                aria-current={
                  navIsActive(target, pathname, search) ? "page" : undefined
                }
              >
                <NavIcon target={target} />
                {label}
              </Link>
            ))
          ) : workspace ? <Link to="/parking" className="is-active" aria-current="page">3D</Link> : (
            <>
              <Link
                to="/bai-do"
                className={pathname === "/bai-do" ? "is-active" : ""}
              >
                Xem bãi đỗ
              </Link>
              <AnchorLink id="gioi-thieu">Giới thiệu</AnchorLink>
              <AnchorLink id="cach-hoat-dong">Cách thức hoạt động</AnchorLink>
              <AnchorLink id="he-thong">Hệ thống</AnchorLink>
            </>
          )}
          {!session && (
            <div className="header__mobile-authlinks">
              <Link className="btn btn--outline" to="/register">Đăng ký</Link>
              <Link className="btn btn--primary" to="/login">Đăng nhập</Link>
            </div>
          )}
        </nav>
      </div>
      {mobileNavOpen && (
        <button
          type="button"
          className="header__mobile-backdrop"
          aria-label="Đóng menu điều hướng"
          onClick={() => setMobileNavOpen(false)}
        />
      )}
      {session && accountModalOpen && (
        <div
          className="header__account-backdrop"
          role="dialog"
          aria-modal="true"
          aria-label="Thông tin cá nhân"
          onMouseDown={(e) => {
            if (e.target === e.currentTarget) setAccountModalOpen(false);
          }}
        >
          <div className="header__account-modal">
            <div className="header__account-modal-head">
              <div className="header__account-modal-user">
                <span className="header__profile-avatar header__profile-avatar--large" aria-hidden="true">
                  {avatarInitial}
                </span>
                <div>
                  <h3>Thông tin cá nhân</h3>
                  <span className="header__profile-role">{roleLabel}</span>
                </div>
              </div>
              <button
                type="button"
                className="header__account-close"
                aria-label="Đóng"
                onClick={() => setAccountModalOpen(false)}
              >
                <svg aria-hidden="true" viewBox="0 0 20 20" width="18" height="18" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round"><path d="m5 5 10 10M15 5 5 15" /></svg>
              </button>
            </div>
            {canEditProfile ? (
              <form className="header__account-form" onSubmit={saveAccountProfile}>
                <dl className="header__account-list">
                  <div>
                    <dt>Tên đăng nhập</dt>
                    <dd>{accountDetails?.username || session.userProfile.username || "—"}</dd>
                  </div>
                  <div>
                    <dt>Chức vụ</dt>
                    <dd>{roleLabel}</dd>
                  </div>
                  {role === "MANAGER" && <div>
                    <dt>Bãi phụ trách</dt>
                    <dd>{assignedLotLabel}</dd>
                  </div>}
                </dl>
                <div className="header__account-fields">
                  <label className="header__account-field">
                    <span>Họ và tên</span>
                    <input
                      type="text"
                      value={accountForm.fullName}
                      onChange={(e) =>
                        setAccountForm((prev) => ({ ...prev, fullName: e.target.value }))
                      }
                      placeholder="Nhập họ và tên"
                      required
                    />
                  </label>
                  <label className="header__account-field">
                    <span>Email</span>
                    <input
                      type="email"
                      value={accountForm.email}
                      onChange={(e) =>
                        setAccountForm((prev) => ({ ...prev, email: e.target.value }))
                      }
                      placeholder="Nhập địa chỉ email"
                    />
                  </label>
                  <label className="header__account-field">
                    <span>Số điện thoại</span>
                    <input
                      type="tel"
                      value={accountForm.phoneNumber}
                      onChange={(e) =>
                        setAccountForm((prev) => ({ ...prev, phoneNumber: e.target.value }))
                      }
                      placeholder="Nhập số điện thoại"
                    />
                  </label>
                </div>
                {accountLoading && (
                  <p className="header__account-loading">Đang đồng bộ thông tin tài khoản…</p>
                )}
                {accountError && (
                  <p className="header__account-alert header__account-alert--error" role="alert">
                    {accountError}
                  </p>
                )}
                {accountNotice && (
                  <p className="header__account-alert header__account-alert--success" role="status">
                    {accountNotice}
                  </p>
                )}
                <div className="header__account-modal-foot">
                  <button
                    type="button"
                    className="btn btn--outline"
                    onClick={() => setAccountModalOpen(false)}
                  >
                    Đóng
                  </button>
                  <button
                    type="submit"
                    className="btn btn--primary"
                    disabled={accountSaving}
                  >
                    {accountSaving ? "Đang lưu…" : "Lưu thay đổi"}
                  </button>
                </div>
              </form>
            ) : (
              <>
                <dl className="header__account-list">
                  <div>
                    <dt>Họ và tên</dt>
                    <dd>{accountDetails?.fullName || session.userProfile.fullName || "Chưa cập nhật"}</dd>
                  </div>
                  <div>
                    <dt>Tên đăng nhập</dt>
                    <dd>{accountDetails?.username || session.userProfile.username || "—"}</dd>
                  </div>
                  <div>
                    <dt>Chức vụ</dt>
                    <dd>{roleLabel}</dd>
                  </div>
                  {role === "STAFF" && <div>
                    <dt>Bãi làm việc</dt>
                    <dd>{assignedLotLabel}</dd>
                  </div>}
                  <div>
                    <dt>Email</dt>
                    <dd>{accountDetails?.email || session.userProfile.email || "Chưa cập nhật"}</dd>
                  </div>
                  <div>
                    <dt>Số điện thoại</dt>
                    <dd>
                      {accountDetails?.phoneNumber ||
                        accountDetails?.phone ||
                        session.userProfile.phoneNumber ||
                        session.userProfile.phone ||
                        "Chưa cập nhật"}
                    </dd>
                  </div>
                  <div>
                    <dt>Trạng thái</dt>
                    <dd>
                      {(accountDetails?.approvalStatus ||
                        accountDetails?.status ||
                        session.userProfile.status ||
                        "ACTIVE") === "ACTIVE"
                        ? "Đang hoạt động"
                        : accountDetails?.approvalStatus ||
                          accountDetails?.status ||
                          session.userProfile.status}
                    </dd>
                  </div>
                </dl>
                <p className="header__account-staff-note">
                  Tài khoản Nhân viên chỉ xem thông tin cá nhân. Liên hệ Quản trị viên hoặc Quản lý nếu cần thay đổi.
                </p>
                {accountLoading && (
                  <p className="header__account-loading">Đang đồng bộ thông tin tài khoản…</p>
                )}
                <div className="header__account-modal-foot">
                  <button
                    type="button"
                    className="btn btn--outline"
                    onClick={() => setAccountModalOpen(false)}
                  >
                    Đóng
                  </button>
                </div>
              </>
            )}
          </div>
        </div>
      )}
    </header>
  );
}
