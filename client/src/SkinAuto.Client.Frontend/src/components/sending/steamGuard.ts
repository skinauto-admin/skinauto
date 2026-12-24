// Mirrors the server SteamGuardChannel enum; the contract types the guards as bare numbers.
export const STEAM_GUARD = {
  emailCode: 2,
  deviceCode: 3,
  deviceConfirmation: 4,
  emailConfirmation: 5
} as const;
