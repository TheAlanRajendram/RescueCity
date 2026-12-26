import type { CarSpec } from "../physics/carBody";
import type { Role } from "../core/types";

export type VehicleModel = "sedan" | "hatch" | "van" | "pickup" | "police" | "fire" | "ambulance" | "taxi" | "suv";

export const VEHICLE_SPECS: Record<VehicleModel, CarSpec> = {
  sedan: { length: 4.5, width: 1.9, height: 1.45, mass: 1300, maxSpeed: 30, accel: 7, brake: 14, reverseMax: 7, wheelBase: 2.7, maxSteer: 0.6, grip: 9 },
  hatch: { length: 3.9, width: 1.8, height: 1.5, mass: 1100, maxSpeed: 27, accel: 7.5, brake: 14, reverseMax: 7, wheelBase: 2.4, maxSteer: 0.62, grip: 9 },
  van: { length: 5.2, width: 2.05, height: 2.2, mass: 2000, maxSpeed: 24, accel: 5, brake: 11, reverseMax: 6, wheelBase: 3.2, maxSteer: 0.55, grip: 8 },
  pickup: { length: 5.1, width: 2.0, height: 1.8, mass: 1800, maxSpeed: 28, accel: 6.5, brake: 12, reverseMax: 7, wheelBase: 3.1, maxSteer: 0.56, grip: 8.5 },
  police: { length: 4.8, width: 1.95, height: 1.5, mass: 1600, maxSpeed: 42, accel: 11, brake: 18, reverseMax: 9, wheelBase: 2.85, maxSteer: 0.6, grip: 10 },
  fire: { length: 8.8, width: 2.5, height: 3.1, mass: 9000, maxSpeed: 31, accel: 6.5, brake: 12, reverseMax: 6, wheelBase: 5.0, maxSteer: 0.55, grip: 8 },
  ambulance: { length: 6.0, width: 2.2, height: 2.7, mass: 3000, maxSpeed: 36, accel: 8.5, brake: 15, reverseMax: 7, wheelBase: 3.6, maxSteer: 0.56, grip: 9 },
  taxi: { length: 4.5, width: 1.9, height: 1.62, mass: 1300, maxSpeed: 30, accel: 7, brake: 14, reverseMax: 7, wheelBase: 2.7, maxSteer: 0.6, grip: 9 },
  suv: { length: 4.8, width: 2.0, height: 1.85, mass: 2000, maxSpeed: 28, accel: 6.5, brake: 13, reverseMax: 7, wheelBase: 2.85, maxSteer: 0.57, grip: 8.8 },
};

export const CIVILIAN_MODELS: VehicleModel[] = ["sedan", "sedan", "hatch", "hatch", "van", "pickup", "taxi", "suv"];

export const SERVICE_MODEL: Record<Role, VehicleModel> = {
  police: "police",
  fire: "fire",
  medic: "ambulance",
};

export const CAR_COLORS = [
  "#d8dde3", "#24272c", "#b0161e", "#1d4fa3", "#f2c230", "#2c8c4a", "#7a8693", "#e86f1c", "#6b3fa0", "#9fd0e8",
];
