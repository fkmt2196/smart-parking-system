import { useEffect, useState } from "react";
import { Feedback, useResource } from "./WorkspaceUI.jsx";
import { apiRequest } from "../services/api.js";

const money = (value) =>
  new Intl.NumberFormat("vi-VN", { style: "currency", currency: "VND" }).format(value || 0);

export default function RevenueReport({ lotId, isAdmin = false, revision = 0, title = "Báo cáo doanh thu" }) {
  const now = new Date();
  const [year, setYear] = useState(now.getFullYear());
  const [month, setMonth] = useState(now.getMonth() + 1);
  const [selectedLotId, setSelectedLotId] = useState(lotId ? String(lotId) : "");
  const [lots, setLots] = useState([]);
  const [lotsError, setLotsError] = useState("");
  useEffect(() => {
    if (!isAdmin) return;
    apiRequest("/v1/parking-lots?pageNumber=1&pageSize=100")
      .then((response) => {
        const payload = response?.data || response;
        setLots(Array.isArray(payload) ? payload : payload?.items || []);
      })
      .catch((error) => setLotsError(error.message || "Không tải được danh sách bãi."));
  }, [isAdmin]);
  const report = useResource(
    `/v1/parking-sessions/monthly-stats?year=${year}&month=${month}${selectedLotId ? `&lotId=${selectedLotId}` : ""}`,
    revision,
  );
  const data = report.data?.data || report.data;
  return (
    <section className="workspace-panel">
      <div className="workspace-heading">
        <div><h2>{title}</h2><p>Doanh thu ghi nhận từ các phiên đã thanh toán.</p></div>
        <div className="workspace-filters">
          {isAdmin && <label>Bãi<select value={selectedLotId} onChange={(e) => setSelectedLotId(e.target.value)}><option value="">Toàn hệ thống</option>{lots.map((lot) => <option key={lot.id ?? lot.lotId} value={lot.id ?? lot.lotId}>{lot.name || lot.lotName}</option>)}</select></label>}
          <label>Tháng<select value={month} onChange={(e) => setMonth(Number(e.target.value))}>{Array.from({ length: 12 }, (_, i) => <option key={i + 1} value={i + 1}>Tháng {i + 1}</option>)}</select></label>
          <label>Năm<select value={year} onChange={(e) => setYear(Number(e.target.value))}>{Array.from({ length: now.getFullYear() - 2000 + 1 }, (_, i) => now.getFullYear() - i).map((y) => <option key={y} value={y}>Năm {y}</option>)}</select></label>
        </div>
      </div>
      <Feedback loading={report.loading} error={lotsError || report.error} />
      {!report.error && !report.loading && data && <>
        <article className="manager-metrics"><div><span>{selectedLotId ? "Tổng doanh thu bãi trong tháng" : "Tổng doanh thu toàn hệ thống trong tháng"}</span><strong>{money(data.totalRevenue)}</strong></div><div><span>Lượt xe vào</span><strong>{data.totalCheckIns ?? 0}</strong></div><div><span>Lượt xe ra</span><strong>{data.totalCheckOuts ?? 0}</strong></div></article>
        <div className="workspace-table"><table><thead><tr><th>Ngày</th><th>Xe vào</th><th>Xe ra</th><th>Doanh thu</th></tr></thead><tbody>{(data.days || []).map((day) => <tr key={day.date}><td>{new Date(`${day.date}T00:00:00`).toLocaleDateString("vi-VN")}</td><td>{day.checkIns}</td><td>{day.checkOuts}</td><td>{money(day.revenue)}</td></tr>)}</tbody></table></div>
      </>}
    </section>
  );
}
