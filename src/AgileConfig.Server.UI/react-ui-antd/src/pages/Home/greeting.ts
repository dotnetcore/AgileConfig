export type GreetingId =
  | 'pages.home.greeting.morning'
  | 'pages.home.greeting.noon'
  | 'pages.home.greeting.afternoon'
  | 'pages.home.greeting.evening';

/** Locale key of the home page greeting for a local hour (0-23). */
export function getGreetingId(hour: number): GreetingId {
  if (hour >= 5 && hour < 11) {
    return 'pages.home.greeting.morning';
  }
  if (hour >= 11 && hour < 13) {
    return 'pages.home.greeting.noon';
  }
  if (hour >= 13 && hour < 18) {
    return 'pages.home.greeting.afternoon';
  }
  return 'pages.home.greeting.evening';
}
