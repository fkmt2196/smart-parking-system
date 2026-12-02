import { useCallback, useEffect, useState, useSyncExternalStore } from "react";
import { Link } from "react-router-dom";
import AnchorLink from "../components/AnchorLink.jsx";
import useScrollReveal from "../components/useScrollReveal.js";
import { apiRequest } from "../services/api.js";
import {
  getAuthSession,
  subscribeAuthSession,
} from "../services/authSession.js";

const methods = [
  {
    id: "the-cung",
    title: "Nhân viên vận hành tại bãi",
    icon: "card",
    steps: [
      {
        title: "Ghi nhận xe vào",
        text: "Nhân viên nhập hoặc đối chiếu biển số từ ảnh, sau đó tạo phiên gửi xe thử nghiệm.",
      },
      {
        title: "Xác minh vị trí thực tế",
        text: "Nhân viên được phân công kiểm tra xe và ghép phiên với ô đỗ tương ứng.",
      },
      {
        title: "Đối chiếu khi xe ra",
        text: "Quy trình kiểm tra biển số và điều kiện phiên trước khi ghi nhận xe rời bãi.",
      },
    ],
  },
  {
    id: "app",
    title: "Khách hàng trải nghiệm trên web",
    icon: "phone",
    steps: [
      {
        title: "Khám phá bãi đỗ công khai",
        text: "Xem các bãi, tầng và trạng thái ô mà không cần đăng nhập. Ô trống chưa được giữ cho bạn.",
      },
      {
        title: "Tạo tài khoản bằng email OTP",
        text: "Xác minh email bạn có quyền sử dụng để trải nghiệm khu vực khách hàng.",
      },
      {
        title: "Xem phương tiện và phiên của tôi",
        text: "Khai báo phương tiện thử nghiệm và xem những phiên liên kết với tài khoản của bạn.",
      },
    ],
  },
];

function Icon({ name }) {
  const common = {
    width: 30,
    height: 30,
    viewBox: "0 0 24 24",
    fill: "none",
    stroke: "currentColor",
    strokeWidth: 1.8,
    strokeLinecap: "round",
    strokeLinejoin: "round",
    "aria-hidden": true,
  };
  if (name === "card")
    return (
      <svg {...common}>
        <rect x="3" y="5" width="18" height="14" rx="2" />
        <line x1="3" y1="10" x2="21" y2="10" />
        <line x1="7" y1="15" x2="11" y2="15" />
      </svg>
    );
  if (name === "phone")
    return (
      <svg {...common}>
        <rect x="7" y="2" width="10" height="20" rx="2" />
        <line x1="11" y1="18" x2="13" y2="18" />
      </svg>
    );
  if (name === "camera")
    return (
      <svg {...common}>
        <path d="M4 8h3l2-3h6l2 3h3v11H4z" />
        <circle cx="12" cy="13" r="3.5" />
      </svg>
    );
  return (
    <svg {...common}>
      <path d="M12 21s-7-6.2-7-11a7 7 0 0 1 14 0c0 4.8-7 11-7 11z" />
      <circle cx="12" cy="10" r="2.5" />
    </svg>
  );
}

function SectionHead({ id, tag, title, text }) {
  return (
    <div className="section-head">
      <h2 id={id}>{title}</h2>
      <span className="tag">{tag}</span>
      {text && <p>{text}</p>}
    </div>
  );
}

function ClosingVisual() {
  return (
    <div className="closing-visual" data-visual role="img" aria-label="Các khu vực trong hệ thống: bãi đỗ, phiên gửi xe và tài khoản">
      <span>Bãi đỗ</span>
      <span>Ô đỗ</span>
      <span>Phiên gửi xe</span>
      <span>Biển số</span>
      <span>Ca trực</span>
      <span>Doanh thu</span>
    </div>
  );
}

function ParkingOverviewVisual({ systemStatus, apiStatusLabel, healthOnline, infoOnline }) {
  return (
    <div className="hero-parking-visual ui app fill home-app-frame" data-visual data-ui role="img" aria-label={`Tổng quan bãi đỗ và trạng thái hệ thống: ${apiStatusLabel}`}>
      <div className="hero-parking-visual__header">
        <div>
          <span className="hero-parking-visual__eyebrow">TỔNG QUAN MINH HỌA</span>
          <strong>Trạng thái vận hành</strong>
        </div>
      </div>
      <div className="hero-parking-visual__body">
        <div className="hero-parking-map" aria-label="Sơ đồ ô đỗ minh họa">
          <div className="hero-parking-map__label"><span>Bãi mẫu · Khu A</span><span>12 ô mô phỏng</span></div>
          <svg viewBox="0 0 560 300" role="img" aria-label="Sơ đồ bãi đỗ với các ô trống và đang sử dụng">
            <rect x="8" y="8" width="544" height="284" rx="14" fill="#edf3f5" />
            <path d="M24 150h512" stroke="#d1dcdf" strokeWidth="52" strokeLinecap="round" />
            <path d="M24 150h512" stroke="#fff" strokeWidth="2" strokeDasharray="12 12" />
            <g stroke="#9eb2b8" strokeWidth="2">
              <rect x="34" y="28" width="84" height="78" rx="8" fill="#dff2ea" />
              <rect x="126" y="28" width="84" height="78" rx="8" fill="#dff2ea" />
              <rect x="218" y="28" width="84" height="78" rx="8" fill="#f8e9cb" />
              <rect x="310" y="28" width="84" height="78" rx="8" fill="#dff2ea" />
              <rect x="402" y="28" width="84" height="78" rx="8" fill="#dce8fb" />
              <rect x="34" y="194" width="84" height="78" rx="8" fill="#dff2ea" />
              <rect x="126" y="194" width="84" height="78" rx="8" fill="#f8e9cb" />
              <rect x="218" y="194" width="84" height="78" rx="8" fill="#dff2ea" />
              <rect x="310" y="194" width="84" height="78" rx="8" fill="#dff2ea" />
              <rect x="402" y="194" width="84" height="78" rx="8" fill="#dff2ea" />
            </g>
            <g fill="#fff" stroke="#748994" strokeWidth="2">
              <rect x="54" y="47" width="44" height="39" rx="10" />
              <rect x="146" y="47" width="44" height="39" rx="10" />
              <rect x="330" y="47" width="44" height="39" rx="10" />
              <rect x="238" y="214" width="44" height="39" rx="10" />
              <rect x="330" y="214" width="44" height="39" rx="10" />
            </g>
            <g fill="#405d69">
              <circle cx="76" cy="66" r="3" /><circle cx="168" cy="66" r="3" />
              <circle cx="352" cy="66" r="3" /><circle cx="260" cy="233" r="3" />
              <circle cx="352" cy="233" r="3" />
            </g>
          </svg>
          <div className="hero-parking-map__legend"><span><i className="is-free" />Còn trống</span><span><i className="is-used" />Đang sử dụng</span><span><i className="is-held" />Đang giữ chỗ</span></div>
        </div>
        <div className="hero-parking-metrics">
          <article><span>Ô trống</span><strong>08</strong><small>số liệu minh họa</small></article>
          <article><span>Đang sử dụng</span><strong>02</strong><small>số liệu minh họa</small></article>
          <article className="hero-parking-metrics__api">
            <span>Trạng thái API</span>
            <strong><i className={healthOnline && infoOnline ? "is-online" : ""} />{apiStatusLabel}</strong>
            <small>{systemStatus.info?.environment || "Đang lấy thông tin môi trường"}</small>
          </article>
        </div>
      </div>
    </div>
  );
}

export default function Home() {
  const revealRef = useScrollReveal();
  const session = useSyncExternalStore(
    subscribeAuthSession,
    getAuthSession,
    getAuthSession,
  );
  const [systemStatus, setSystemStatus] = useState({
    health: null,
    info: null,
    healthError: "",
    infoError: "",
    loading: true,
    checkedAt: null,
  });
  const loadSystemStatus = useCallback(async () => {
    setSystemStatus((current) => ({ ...current, loading: true }));
    const [healthResult, infoResult] = await Promise.allSettled([
      apiRequest("/system/health"),
      apiRequest("/system/info"),
    ]);

    setSystemStatus({
      health: healthResult.status === "fulfilled" ? healthResult.value : null,
      info: infoResult.status === "fulfilled" ? infoResult.value : null,
      healthError:
        healthResult.status === "rejected" ? healthResult.reason.message : "",
      infoError:
        infoResult.status === "rejected" ? infoResult.reason.message : "",
      loading: false,
      checkedAt: new Date(),
    });
  }, []);

  useEffect(() => {
    void loadSystemStatus();
  }, [loadSystemStatus]);

  useEffect(() => {
    let current = true;
    let momentsModule;
    import(/* @vite-ignore */ new URL(`${import.meta.env.BASE_URL}assets/moments/moments.js`, window.location.origin).href).then((module) => {
      momentsModule = module;
      if (current) return module.mountAll(document);
      return undefined;
    });
    import(/* @vite-ignore */ new URL(`${import.meta.env.BASE_URL}assets/motion/motion.js`, window.location.origin).href);
    return () => {
      current = false;
      momentsModule?.unmountAll(document);
    };
  }, []);

  const healthOnline = systemStatus.health?.status === "Healthy";
  const infoOnline = systemStatus.info?.status === "Online";
  const apiOnline = healthOnline && infoOnline;
  const apiPartiallyOnline = healthOnline || infoOnline;
  const apiStatusLabel = apiOnline
    ? "Đang hoạt động"
    : apiPartiallyOnline
      ? "Hoạt động một phần"
      : "Chưa kết nối";
  const formatTimestamp = (value) => {
    if (!value) return "Chưa có dữ liệu";
    const date = new Date(value);
    return Number.isNaN(date.getTime())
      ? "Chưa có dữ liệu"
      : date.toLocaleString("vi-VN");
  };

  return (
    <>
      <section id="gioi-thieu" className="home hero" data-enter aria-labelledby="home-title" ref={revealRef}>
        <div className="container wrap hero__inner">
        <div className="hero__text hero-text">
          <div className="hero__copy">
            <span className="tag"><i aria-hidden="true" /> Một hệ thống cho 4 vai trò</span>
            <h1 id="home-title">Trung tâm vận hành bãi đỗ xe</h1>
            <p className="lead">
              Theo dõi chỗ đỗ, tiếp nhận xe, đối chiếu biển số và xử lý đặt chỗ
              trong cùng một luồng dữ liệu cho khách hàng và đội vận hành.
            </p>
            <div className="hero__cta">
              <AnchorLink id="cach-hoat-dong" className="btn btn--primary btn--lg">Xem quy trình</AnchorLink>
              {session?.userProfile.role === "USER" ? (
                <Link to="/customer" className="btn btn--outline btn--lg">Xem bãi đỗ</Link>
              ) : !session ? (
                <Link to="/bai-do" className="btn btn--dark-outline btn--lg">Xem bãi đỗ</Link>
              ) : null}
            </div>
          </div>
          <ParkingOverviewVisual systemStatus={systemStatus} apiStatusLabel={apiStatusLabel} healthOnline={healthOnline} infoOnline={infoOnline} />
        </div>
        </div>
      </section>

      <section
        id="cach-hoat-dong"
        className="home band band--white home-section"
        aria-labelledby="workflow-title"
      >
        <div className="container section wrap">
          <SectionHead
            id="workflow-title"
            tag="Cách thức hoạt động"
            title="Hai luồng, một hệ thống"
            text="Đội vận hành xử lý xe tại bãi. Khách hàng tự xem chỗ, đặt xe và theo dõi phiên của mình."
          />
          <div className="ui app fill home-app-frame" data-visual role="region" aria-label={`Giao diện Smart Parking. ${systemStatus.info?.service || "Smart Parking API"}; trạng thái ${apiStatusLabel}; môi trường ${systemStatus.info?.environment || "chưa có dữ liệu"}`}>
            <div className="app__pane app__pane--list home-app-frame__nav">
              <div className="home-app-frame__brand"><span aria-hidden="true">P</span><strong>Smart Parking</strong></div>
              <small>KHÔNG GIAN LÀM VIỆC</small>
              <span>Bãi đỗ</span><span>Ô đỗ</span><span>Đặt chỗ</span>
              <span>Phiên gửi xe</span><span>Vé gửi xe</span><span>Tài khoản</span>
              <span>Ca trực</span><span>Doanh thu</span><span>Nhật ký</span>
            </div>
            <div className="app__pane app__pane--open home-app-frame__status">
              <div className="home-app-frame__topline"><span>TRẠNG THÁI HỆ THỐNG</span><span>{systemStatus.loading ? "Đang kiểm tra" : apiStatusLabel}</span><button type="button" onClick={() => void loadSystemStatus()} disabled={systemStatus.loading}>Làm mới</button></div>
              <strong className="home-app-frame__service">{systemStatus.info?.service || "Smart Parking API"}</strong>
              <dl className="api-status-card__details">
                <div><dt>Health check</dt><dd>{systemStatus.health?.status || (systemStatus.healthError ? "Không khả dụng" : "Đang kiểm tra")}</dd></div>
                <div><dt>API hệ thống</dt><dd>{systemStatus.info?.status || (systemStatus.infoError ? "Không khả dụng" : "Đang kiểm tra")}</dd></div>
                <div><dt>Môi trường</dt><dd>{systemStatus.info?.environment || "Chưa có dữ liệu"}</dd></div>
                <div><dt>Kiểm tra lần cuối</dt><dd>{formatTimestamp(systemStatus.checkedAt)}</dd></div>
              </dl>
            </div>
          </div>
          <div className="grid-2">
            {methods.map((m) => (
              <article
                key={m.id}
                className="card card--soft home-interactive-card"
              >
                <div className="card__head">
                  <span className="icon-box icon-box--blue">
                    <Icon name={m.icon} />
                  </span>
                  <h3>{m.title === "Khách hàng trải nghiệm trên web" ? "Ứng dụng web cho khách hàng" : m.title}</h3>
                </div>
                <ol className="steps">
                  {m.steps.map((s, i) => (
                    <li key={s.title}>
                      <span className="steps__num">{i + 1}</span>
                      <div>
                        <strong>{s.title}</strong>
                        <div className="muted">{s.text}</div>
                      </div>
                    </li>
                  ))}
                </ol>
              </article>
            ))}
          </div>
        </div>
      </section>

      <section
        id="he-thong"
        className="home home-section"
        aria-labelledby="system-title"
      >
        <div className="container section wrap">
        <SectionHead id="system-title" tag="Hệ thống" title="Dữ liệu vận hành bãi xe" />
        <div className="grid-2">
          <article className="card card--dark home-interactive-card">
            <span className="icon-box icon-box--yellow">
              <Icon name="camera" />
            </span>
            <h3>Ảnh hỗ trợ đối chiếu biển số</h3>
            <p>
              Nhân viên có thể dùng ảnh để nhận diện và đối chiếu biển số trong
              quy trình vận hành. Kết quả AI cần được kiểm tra lại trước khi xác
              nhận. Hãy dùng ảnh mẫu, tránh tải hình chứa thông tin cá nhân
              không cần thiết.
            </p>
            <div className="chips-row">
              <div className="chip-box">
                <small>AI hỗ trợ</small>
                <strong>Gợi ý biển số</strong>
              </div>
              <div className="chip-box">
                <small>Nhân viên</small>
                <strong>Đối chiếu thực tế</strong>
              </div>
            </div>
          </article>

          <figure className="recognition-flow" data-visual role="img" aria-label="Luồng hỗ trợ đối chiếu biển số">
            <div className="recognition-flow__stage"><Icon name="camera" /><span>01</span><strong>Ảnh đầu vào</strong><small>Tiếp nhận tại quầy</small></div>
            <div className="recognition-flow__stage"><Icon name="card" /><span>02</span><strong>Gợi ý nhận diện</strong><small>AI hỗ trợ xử lý</small></div>
            <div className="recognition-flow__stage recognition-flow__stage--final"><Icon name="phone" /><span>03</span><strong>Nhân viên xác nhận</strong><small>Đối chiếu thực tế</small></div>
          </figure>
        </div>
        </div>
      </section>

      <section className="home home-statement" data-moment="letters-assemble" data-moment-opts='{"spread": 0.8}' aria-labelledby="statement-title">
        <div className="container wrap">
          <h2 id="statement-title" className="mo-la__type">Bãi xe. Thành dữ liệu.</h2>
          <p className="mo-la__sub">Theo dõi quy trình tại bãi và trạng thái của hệ thống trong cùng một nơi.</p>
          <ol className="statement-steps" aria-label="Các bước vận hành">
            <li>Ghi nhận</li>
            <li>Đối chiếu</li>
            <li>Theo dõi</li>
          </ol>
        </div>
      </section>

      {!session && (
        <section className="home home-closing" aria-labelledby="closing-title">
          <div className="container wrap cta">
            <h2 id="closing-title">Trải nghiệm quản lý bãi xe</h2>
            <p>Đăng ký hoặc đăng nhập để xem phương tiện và theo dõi phiên gửi xe của bạn.</p>
            <div className="cta__actions">
              <Link to="/login" className="btn btn--primary btn--lg">
                Đăng nhập
              </Link>
              <Link to="/thong-tin/dieu-kien" className="home-cta-link">
                Đọc điều kiện trải nghiệm ↗
              </Link>
            </div>
            <ClosingVisual />
          </div>
        </section>
      )}
    </>
  );
}
