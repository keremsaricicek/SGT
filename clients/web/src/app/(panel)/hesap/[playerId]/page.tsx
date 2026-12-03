import { AccountPage } from "@/features/player-accounts";

export default async function Page({ params }: { params: Promise<{ playerId: string }> }) {
  const { playerId } = await params;
  return <AccountPage playerId={decodeURIComponent(playerId)} />;
}
