import en from './locales/en.json'
import ro from './locales/ro.json'

type Dictionary = Record<string, string>
const dictionaries: Record<string, Dictionary> = { en, ro }

export function getLocale(){
  const stored = localStorage.getItem('locale') || 'en'
  return dictionaries[stored] ? stored : 'en'
}

export function setLocale(locale: string){
  const normalized = dictionaries[locale] ? locale : 'en'
  localStorage.setItem('locale', normalized)
  window.dispatchEvent(new CustomEvent('localechange', { detail: normalized }))
}

export function t(key: string){
  const locale = getLocale()
  return dictionaries[locale]?.[key] ?? dictionaries.en[key] ?? key
}

export function availableLocales(){
  return Object.keys(dictionaries)
}
