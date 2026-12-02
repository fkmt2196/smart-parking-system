import { useMemo, useRef, useState } from "react";
import { Link } from "react-router-dom";
import ParkingCanvas from "../components/ParkingCanvas.jsx";
import { Feedback, itemsOf, useResource } from "../components/WorkspaceUI.jsx";
import { sceneStatuses, sceneToDefinition } from "../services/parkingScene.js";
import { useSceneSnapshot } from "../services/useSceneSnapshot.js";
import "../parking-scene.css";
import "../public-parking.css";

export default function PublicParkingPage() {
  const lots = useResource("/v1/parking-lots?pageNumber=1&pageSize=100", "public-parking-lots", { allPages: "pageNumber" });
  const choices = itemsOf(lots.data).map((lot) => ({ id: lot.id ?? lot.lotId, name: lot.name ?? lot.lotName, address: lot.address }));
  const [selectedLotId, setSelectedLotId] = useState("");
  const selectedLot = choices.find((lot) => String(lot.id) === selectedLotId) || choices[0];
  const snapshot = useSceneSnapshot(selectedLot?.id, 0, "public-guest");
  const scene = snapshot.data?.id === selectedLot?.id ? snapshot.data : null;
  const definition = useMemo(() => sceneToDefinition(scene), [scene]);
  const floors = definition?.liveFloors || [];
  const [selectedFloorId, setSelectedFloorId] = useState("");
  const floor = floors.find((item) => String(item.id) === selectedFloorId) || floors[0];
  const canvas = useRef(null);
  const counts = (floor?.slots || []).reduce((result, slot) => ({ ...result, [slot.status]: (result[slot.status] || 0) + 1 }), {});

  return <section className="public-parking container">
    <div className="public-parking__intro">
      <div><span className="tag">Khám phá bãi đỗ</span><h1>Xem mô hình các bãi xe</h1><p>Chọn bãi và tầng để xem mô hình cùng tình trạng chỗ đỗ. Không cần đăng nhập.</p></div>
      <Link className="btn btn--primary" to="/register">Đăng ký để đặt chỗ</Link>
    </div>
    <section className="workspace-panel public-parking__filters" aria-label="Chọn bãi và tầng">
      <label>Bãi đỗ<select aria-label="Bãi đỗ" value={selectedLot?.id || ""} disabled={lots.loading || !choices.length} onChange={(event) => { setSelectedLotId(event.target.value); setSelectedFloorId(""); }}>
        {!choices.length && <option value="">{lots.loading ? "Đang tải bãi…" : "Chưa có bãi hoạt động"}</option>}
        {choices.map((lot) => <option key={lot.id} value={lot.id}>{lot.name}</option>)}
      </select></label>
      <label>Tầng<select aria-label="Tầng" value={floor?.id || ""} disabled={!floors.length} onChange={(event) => setSelectedFloorId(event.target.value)}>
        {!floors.length && <option value="">Chưa có tầng</option>}
        {floors.map((item) => <option key={item.id} value={item.id}>{item.name}</option>)}
      </select></label>
    </section>
    <Feedback loading={lots.loading || snapshot.loading} error={lots.error || snapshot.error} />
    {scene && floor && <>
      <section className="public-parking__summary">
        <div><span>Bãi xe</span><strong>{scene.name}</strong><small>{scene.address || selectedLot?.address || ""}</small></div>
        <div><span>Tầng đang xem</span><strong>{floor.name}</strong><small>{floor.zoneName}</small></div>
        <div><span>Sức chứa tầng</span><strong>{floor.slots.length}</strong><small>Vị trí đỗ</small></div>
        <div><span>Chỗ trống</span><strong>{counts.EMPTY || 0}</strong><small>Cập nhật từ hệ thống</small></div>
      </section>
      <section className="public-parking__model workspace-panel">
        <div className="parking-panel-title"><div><strong>{scene.name} / {floor.name}</strong><small>{scene.isActive ? "Đang hoạt động" : "Bãi tạm ngừng"}</small></div></div>
        <ParkingCanvas definition={definition} floorId={floor.id} role="GUEST" viewerRef={canvas} onSelect={() => {}} onFloor={() => {}} />
        <p className="parking-view-note">Kéo để xoay mô hình, cuộn để phóng to hoặc thu nhỏ. Màu sắc thể hiện tình trạng các vị trí đỗ.</p>
      </section>
      <section className="workspace-panel public-parking__slots">
        <h2>Tình trạng vị trí đỗ</h2>
        <div className="public-parking__slot-grid">{floor.slots.map((slot) => <article key={slot.id} className={`public-parking__slot public-parking__slot--${String(slot.status).toLowerCase()}`}><strong>{slot.code}</strong><span>{sceneStatuses[slot.status] || slot.status}</span></article>)}</div>
      </section>
    </>}
  </section>;
}
