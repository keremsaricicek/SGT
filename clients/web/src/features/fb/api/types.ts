import type { Schemas } from "@/shared/api/client";

/** F&B tipleri (Spec 031-033); sözleşmeden üretilir, elle yazılmaz. */
export type Outlet = Schemas["OutletView"];
export type MenuItem = Schemas["MenuItemView"];
export type TabSummary = Schemas["TabSummary"];
export type TabPage = Schemas["TabPage"];
export type Tab = Schemas["TabView"];
export type TabLine = Schemas["TabLineView"];
export type VoidRequest = Schemas["VoidRequestView"];
export type TabPayment = Schemas["TabPaymentView"];
export type PaymentInput = Schemas["PaymentRequest"];
export type StockItem = Schemas["StockItemView"];
export type StockMovement = Schemas["MovementView"];
export type MovementPage = Schemas["MovementPage"];
export type Recipe = Schemas["RecipeView"];
export type RecipeLine = Schemas["RecipeLineInput"];

export const OUTLET_KINDS = ["CasinoBar", "Restaurant"] as const;
export const TAB_STATUSES = ["Open", "Closed"] as const;
export const PAYMENT_METHODS = ["Cash", "Comp", "RoomCharge"] as const;
export type PaymentMethod = (typeof PAYMENT_METHODS)[number];
