# Which airports have stop bars? (state of research, 2026-11-25)

Source: the official public AIP / eAIP of each country (AD 2 "Stop bars" lines, lighting sections, low visibility procedures), read on
2026-11-25 (AIRAC 29 OCT 2026 where available). **YES** = the AIP states stop bars. **NIL** = the AIP stop-bar field says NIL/none.
NIL does not prove there are none; a missing entry does not prove stop bars exist. Check the current AIP before real use. The pilot
client and the server do not depend on this list: it only tells which airports are worth having a stopbar file for.

## Germany (DFS AIP IFR, 29 OCT 2026, read by OCR)
- **YES (runway / CAT II-III holding positions or all-weather use):** EDDM, EDDN, EDDS, EDDK, EDNY, EDDF, EDDC, EDDE, EDSB, EDLW, EDDP, EDFH
- **Indirect** (procedure for failed stop bars): EDLV, EDDW
- **Apron only:** EDDH (apron 4). **Unclear:** EDDL (clearance/stop bars on TWY M and apron, runway not stated)
- **Not found in the AD 2 text:** EDDB (an airline briefing says stop bars exist), EDDV, EDDG, EDDR, EDJA, EDLP
- Detail per airport: `data/airports/_index.json` (`stopbarsInAip`, `aipNote`)

## United Kingdom (NATS eAIP) - all 31 checked airports YES
EGLL EGKK EGSS EGLC EGGW EGCC EGBB EGPH EGPF EGNX EGGD EGNT EGGP EGPK EGAA EGPD EGHI EGNM EGNJ EGFF EGPE EGAC EGJJ EGJB EGMC EGLF EGPB EGHH EGTE EGSH EGNR

## Ireland (airnav.ie eAIP, 01 OCT 2026)
YES: EIDW EICK EINN EIKN. NIL: EIKY EIWF EIDL EIWT. Not read: EICM.

## France (SIA eAIP)
YES: LFPG LFPO LFLL LFMN LFML LFBO LFSB LFBD LFQQ LFST LFOB. NIL/none: LFRS LFRB LFKJ LFPB LFMT LFRN LFLC LFTH LFBZ LFRK LFMP.

## Belgium, Luxembourg, Netherlands
YES: EBBR EBCI EBLG EBOS ELLX EHAM EHBK. EHRD: only a no-entry bar (TWY V3). NIL: EBAW EBKT EBFN EBBL EHEH EHGG EHLE EHTW.

## Austria, Spain, Portugal
- Austria YES: LOWW LOWS LOWG LOWI LOWK LOWL
- Spain YES: LEMD LEBL LEPA LEMG LEAL LEVC LEZL LEBB LEAS LEIB LEGE LEXJ GCLP GCFV. NIL: GCTS GCRR GCXO
- Portugal YES: LPPT LPPR LPFR LPMA LPPD. NIL: LPPS LPHR LPCS

## Switzerland (EAD Basic, AIP LS, 2026-09/10)
YES: LSZH (E1-E9, G, H1-H3, R7, R8 ...), LSGG (TWY A-G, P, Q; F uncontrolled/LVP only), LSZR (TWY M).
NIL: LSGC LSGS LSMP LSZA LSZB LSZC LSZG LSZS.

## Nordics and Baltics
- Denmark YES: EKCH EKBI EKAH
- Sweden YES: ESSA ESGG ESMS ESSB ESOK ESKN. NIL: ESNU ESNN ESPA ESGJ ESNQ ESGP ESTA ESUT ESNZ ESNS ESNX ESMX ESMQ ESCF ESDF ESSV ESGT ESOW ESCM
- Norway YES: ENGM ENBR ENVA ENZV ENAL ENTO ENRY. NIL: ENTC ENBO ENKR ENHD ENAT ENEV ENOL ENSB ENCN ENDU ENBL ENHF ENKB ENML ENSG
- Finland YES: EFHK. NIL: EFTP EFOU EFRO EFTU EFKT EFJY EFKU EFMA EFPO EFKE EFKK EFET EFIV EFSI EFKS EFHA EFLP EFKI EFSA
- Iceland YES: BIKF. NIL: BIAR
- Estonia YES: EETN. NIL: EETU EEKA EEPU
- Latvia YES: EVRA. NIL: EVLA EVPA EVVA EVAD EVLI EVCA EVRS. Unclear: EVGA
- Lithuania (EAD Basic) YES: EYVI EYKA EYPA EYSA

## Central and Eastern Europe
- Czechia YES: LKPR LKMT. NIL: LKTB LKKV LKPD LKCS LKCV LKKB LKKU LKNA LKVO
- Hungary YES: LHBP (non-specific entry). NIL: LHDC LHNY LHPP LHPR LHSM LHUD LHBC
- Slovenia YES: LJLJ
- Poland: from a presentation of the Polish civil aviation authority (not the AIP): installed at EPWA EPKK EPGD EPWR EPPO EPKT EPRZ EPBY EPLB (EPMO partial); none at EPLL EPSC EPSY EPZG
- Serbia (EAD Basic) YES: LYBE (TWY A, B, C, D1-D7 ...), LYKV (TWY A)
- North Macedonia YES: LWSK (TWY H, F, D, C, B). Malta YES: LMML (stop bar A1)
- Turkey (EAD Basic), stop bars stated at least for: LTAC, LTAI, LTBJ ("Available at TWYs ..."). Istanbul LTFM mentions stop-bar lights/markings, not verified.
- Slovakia (LZIB, LZKZ): no stop bar text in the AIP.

## Not checked (AIP not readable by my method)
- Italy, Greece, Croatia, Bulgaria, Cyprus, Bosnia and Herzegovina: the AIP PDFs in EAD Basic are encrypted or have no readable text layer, Greece's documents have a different layout. Romania: text is partly unreadable (stop-bar rows empty in the extract).
- Poland, Lithuania, Slovakia, Croatia, Serbia: partly from secondary sources or patchy text, see above.

## Method notes
- Germany: OCR of the AIP page images (Windows OCR), searched for "stop bar" / "Haltebalken".
- AT/ES/PT/UK/IE/FR/BE/NL/Nordics/Baltics/CZ/HU/SI: text of the national eAIP.
- CH and the rest of the table marked EAD: EAD Basic (Eurocontrol), a demonstration database that is not for operational use.
