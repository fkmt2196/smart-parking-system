import { Logo } from "./Header.jsx";
import { Link } from "react-router-dom";
import { projectLinks } from "../content/projectInformation.js";
import "../home.css";

export default function Footer() {
  return (
    <footer className="footer">
      <div className="container wrap footer__shell">
        <div className="footer__inner">
          <Logo small />
          <span>Dự án mô phỏng phục vụ học tập và trình diễn OJT</span>
        </div>
        <div className="footer-resources">
          <div className="footer-resources__content">
          <div className="footer-resources__grid">
            <div className="footer-transparency">
              <h2>Điều kiện trải nghiệm bãi đỗ</h2>
              <span className="footer-eyebrow">Thông tin dự án</span>
              <p>Tìm hiểu điều kiện sử dụng, thông tin dữ liệu và cách liên hệ trước khi bắt đầu trải nghiệm.</p>
              <Link to="/thong-tin/chong-gia-mao">
                Nhận biết yêu cầu giả mạo ↗
              </Link>
            </div>
            <nav
              className="footer-resource-links"
              aria-label="Chính sách và thông tin dự án"
            >
              {projectLinks.map((item) => (
                <Link to={`/thong-tin/${item.slug}`} key={item.slug}>
                  <span>
                    <strong>{item.label}</strong>
                    <small>{item.summary}</small>
                  </span>
                  <span aria-hidden="true">↗</span>
                </Link>
              ))}
            </nav>
          </div>
          <div className="footer-bottom">
            <span>Smart-Parking · Thông tin sử dụng</span>
            <span>Không có dịch vụ thu tiền hoặc bảo đảm chỗ đỗ thực tế.</span>
          </div>
          </div>
        </div>
      </div>
    </footer>
  );
}
