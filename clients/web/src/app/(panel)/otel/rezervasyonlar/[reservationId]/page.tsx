import { ReservationDetailPage } from "@/features/hotel";

export default async function Page({ params }: { params: Promise<{ reservationId: string }> }) {
  const { reservationId } = await params;
  return <ReservationDetailPage reservationId={decodeURIComponent(reservationId)} />;
}
