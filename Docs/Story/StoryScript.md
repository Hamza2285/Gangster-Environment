# Story Script: "All Night"

The game is told as flashbacks. Jason sits cuffed in a police interrogation room and tells Detective Moreno the story of the last three years. Each mission is a part of that story. Between missions the game cuts back to the room.

**Format.** Each line has an ID for voice recording and for the StoryScene assets. Lines are kept short so they read on a phone (about 90 characters at most). *Italics* are stage directions and are not shown on screen.

---

## Cast

| Character | Who | Voice |
|---|---|---|
| **Jason** | Driver. Calm, dry and loyal. He plays it cool in the room. | Low and relaxed, with a smile in it |
| **Mia** | Jason's partner. Fearless, quick and funny, and the smarter of the two. | Fast and confident |
| **Detective Moreno** | Tired city cop. He has spent years trying to catch Victor Kane. | Gravelly and patient, sometimes sharp |
| **Victor Kane** | Crime boss. He runs the docks, the club and half the police. | Smooth and quiet. He never shouts. |
| **Dex** | Kane's right hand. Jealous of Jason from day one. | Loud, mocking |
| **Rico** | Runs the gun shop and the firing range. Mia's old friend. | Warm and joking |

## Chapter map

| # | Chapter | Mission (systems the game already has) | Room scene that plays before it |
|---|---|---|---|
| 0 | Prologue | (none) | **P**: built |
| 1 | The Chase | Hamza's intro police chase plus Mia's phone call | Prologue leads into it |
| 2 | The Audition | Street race at Dex's set-up, to impress Kane | **I1** |
| 3 | Clean Hands | Get your gear at the gun shop, train at the range, then defend the club | **I2** |
| 4 | The Delivery | Drive Kane's car to the docks with the police after you | **I3** |
| 5 | Double Cross | An ambush, then get the wounded Mia to the hospital in an ambulance | **I4** |
| 6 | The Docks | The warehouse: burn Kane's cars, then face Kane | **I5** |
| 7 | All Night | (none) | **F**: ending |

---

## P · Prologue (built, kept here for reference)

| ID | Speaker | Line |
|---|---|---|
| P01 | *(no line)* | *Dark room, a lamp buzzing. Jason is alone and cuffed. Moreno enters and drops a folder.* |
| P02 | MORENO | Jason. Long night? |
| P03 | JASON | I've had better. |
| P04 | MORENO | Six cars burned. A warehouse at the docks, gone. And Victor Kane floating in the harbor with two bullets in him. |
| P05 | MORENO | Your prints are on the gun. |
| P06 | JASON | Then you don't need me talking. |
| P07 | MORENO | *(slides a photo across)* I don't need you. I need her. Where's Mia? |
| P08 | JASON | *(looks at the photo)* You want Mia... you're gonna have to hear the whole thing. |
| P09 | MORENO | *(sits back)* I've got all night. |
| P10 | JASON | Three years ago I was just a driver. Fast car, no questions. Then one night Mia and I pulled a job... and every cop in the city came after us. |
| | | *White flash. Caption: THREE YEARS EARLIER* |

## Chapter 1 · The Chase (Hamza's intro, lines already in the game)

| ID | Speaker | Line |
|---|---|---|
| C1-01 | MIA | They're right on us, Jason! |
| C1-02 | JASON | Stay with me, Mia! |
| C1-03 | MIA | Keep up... I'll pull them off you! |
| C1-04 | MIA | Split up! I'll lead them away. Lose the rest! |
| C1-05 | MIA | *(phone)* Jason! Tell me you got away... |
| C1-06 | JASON | Lost every last one of them. You? |
| C1-07 | MIA | Ha! They never stood a chance. That was fun! |
| C1-08 | JASON | You drive like a maniac, you know that? |
| C1-09 | MIA | Says the guy who nearly took out a bus stop. |
| C1-10 | JASON | Thanks for pulling them off me back there. |
| C1-11 | MIA | Anytime. I'll lay low for a while. We'll catch up later. |
| C1-12 | JASON | Later, Mia. Stay safe. |

New line to add at the end of the call. It sets up Chapter 2 and needs Hamza's OK:

| ID | Speaker | Line |
|---|---|---|
| C1-13 | MIA | Oh, and Jason? Somebody saw that chase. Somebody important. |

---

## I1 · Room, before Chapter 2

| ID | Speaker | Line |
|---|---|---|
| I1-01 | MORENO | So you outran my patrol cars. Congratulations. Lots of idiots do. |
| I1-02 | JASON | Not all of them get noticed. |
| I1-03 | MORENO | By Kane. |
| I1-04 | JASON | By Kane. He watched the whole thing from his club. Next day, a guy named Dex shows up at my door. |
| I1-05 | MORENO | *(opens the folder: Dex's mugshot)* Dex Romero. Assault, extortion, two dropped murder charges. |
| I1-06 | JASON | Charming guy. Said the boss wanted to see if I was lucky... or good. |
| I1-07 | MORENO | And which were you? |
| I1-08 | JASON | *(smiles)* Let me tell you about the race. |

## Chapter 2 · The Audition (street race)

**Start (cutscene at the race start)**

| ID | Speaker | Line |
|---|---|---|
| C2-01 | DEX | So you're the hotshot. Mr. Kane thinks you got talent. |
| C2-02 | DEX | I think you got lucky. Win this, and you meet the man. |
| C2-03 | JASON | And if I lose? |
| C2-04 | DEX | Then you walk home. If you can still walk. |
| C2-05 | MIA | *(arrives and leans on the car)* Don't let him scare you. He talks like that to his mother. |

**During the race (short lines that play over the driving)**

| ID | Speaker | Line |
|---|---|---|
| C2-06 | MIA | *(phone)* Inside line on the next turn. Trust me. |
| C2-07 | DEX | *(phone)* Enjoying the view from the back? |
| C2-08 | MIA | *(phone)* Last stretch. Floor it! |

**Win**

| ID | Speaker | Line |
|---|---|---|
| C2-09 | DEX | *(through his teeth)* ...Mr. Kane will see you at the club. |
| C2-10 | MIA | Told you. Good, not lucky. |

**Lose (retry)**

| ID | Speaker | Line |
|---|---|---|
| C2-11 | DEX | Lucky after all. Run it again, hotshot. |

**Kane at the club (cutscene after the win)**

| ID | Speaker | Line |
|---|---|---|
| C2-12 | KANE | Jason. Sit. You drive like a man with nothing to lose. |
| C2-13 | JASON | I've got a car and a rent bill. |
| C2-14 | KANE | Then let's fix the rent. I need drivers who don't panic. |
| C2-15 | KANE | Mia vouches for you. Mia doesn't vouch for anyone. |
| C2-16 | DEX | *(from the bar)* Boss, he's a nobody. |
| C2-17 | KANE | Everybody was a nobody once, Dex. Even you. |

---

## I2 · Room, before Chapter 3

| ID | Speaker | Line |
|---|---|---|
| I2-01 | MORENO | So you went to work for Victor Kane. |
| I2-02 | JASON | I went to work for money. Kane just happened to have it. |
| I2-03 | MORENO | Kane doesn't hire drivers. He hires soldiers. |
| I2-04 | JASON | Found that out fast. First week, Mia drags me to a gun shop. |
| I2-05 | MORENO | *(dry)* Romantic. |
| I2-06 | JASON | It kind of was. |

## Chapter 3 · Clean Hands (gun shop, range, defend the club)

**Gun shop**

| ID | Speaker | Line |
|---|---|---|
| C3-01 | RICO | Mia! And she brought a stray. |
| C3-02 | MIA | Rico, Jason. Jason, Rico. He needs something that doesn't jam. |
| C3-03 | RICO | Everything I sell works. It's the people holding them who jam. |
| C3-04 | RICO | Pick something, then show me you can hit the paper out back. |

**Range (tutorial lines)**

| ID | Speaker | Line |
|---|---|---|
| C3-05 | RICO | Aim, breathe, squeeze. Don't yank it. |
| C3-06 | RICO | Better. Now the moving ones. |
| C3-07 | MIA | Not bad for a driver. |

**Phone call: trouble at the club**

| ID | Speaker | Line |
|---|---|---|
| C3-08 | DEX | *(phone)* The Southside boys are hitting the club. Get here. Now. |
| C3-09 | JASON | We're on our way. |

**Defending the club**

| ID | Speaker | Line |
|---|---|---|
| C3-10 | MIA | Behind the cars! Stay down! |
| C3-11 | DEX | More of them on the roof! |
| C3-12 | MIA | That's the last of them. You okay? |
| C3-13 | JASON | Ask me when my ears stop ringing. |
| C3-14 | KANE | *(arrives and checks the damage)* You stood your ground. Dex... ran for the back door. |
| C3-15 | DEX | I was getting more guns! |
| C3-16 | KANE | Of course you were. |

**Fail (retry)**

| ID | Speaker | Line |
|---|---|---|
| C3-17 | MIA | *(if Jason dies or the club falls)* We lost the club. Let's do that again. Smarter. |

---

## I3 · Room, before Chapter 4

| ID | Speaker | Line |
|---|---|---|
| I3-01 | MORENO | That shootout at the club. Four dead. We called it a gang dispute. |
| I3-02 | JASON | It was a gang dispute. |
| I3-03 | MORENO | Your name wasn't anywhere in the report. |
| I3-04 | JASON | Kane had a lot of friends in your building, detective. |
| I3-05 | MORENO | *(a beat; he doesn't deny it)* ...What did Kane give you next? |
| I3-06 | JASON | His car. And a trunk I wasn't supposed to open. |

## Chapter 4 · The Delivery (drive to the docks, lose the police)

**Start**

| ID | Speaker | Line |
|---|---|---|
| C4-01 | KANE | One car. One trip. The docks, warehouse nine. Nobody opens the trunk. |
| C4-02 | JASON | What's in it? |
| C4-03 | KANE | Your future. Drive carefully. |

**On the way**

| ID | Speaker | Line |
|---|---|---|
| C4-04 | MIA | *(phone)* Cops at the bridge. Somebody tipped them. |
| C4-05 | JASON | Somebody? |
| C4-06 | MIA | *(phone)* Dex was on the phone all morning. Just saying. |
| C4-07 | MIA | *(phone, while wanted)* Lose them before the docks. Kane won't open the gate with a parade behind you. |
| C4-08 | MIA | *(phone, after losing them)* Clean. Get to warehouse nine. |

**At the docks**

| ID | Speaker | Line |
|---|---|---|
| C4-09 | KANE | You were late. |
| C4-10 | JASON | Your boy Dex invited the police. |
| C4-11 | KANE | *(looks at Dex for a long second)* ...Dex. Walk with me later. |
| C4-12 | KANE | *(to Jason)* Here. Your cut. Buy something that goes fast. |

**Fail**

| ID | Speaker | Line |
|---|---|---|
| C4-13 | MIA | *(car wrecked or busted)* Kane's going to want that car back in one piece. Try again. |

---

## I4 · Room, before Chapter 5

| ID | Speaker | Line |
|---|---|---|
| I4-01 | MORENO | Warehouse nine. You know what was in that trunk? |
| I4-02 | JASON | I never opened it. |
| I4-03 | MORENO | Ledgers. Every cop, every judge Kane ever paid. |
| I4-04 | JASON | *(first real reaction)* ...Huh. |
| I4-05 | MORENO | That made you dangerous to him. You just didn't know it yet. |
| I4-06 | JASON | We figured it out. The hard way. |

## Chapter 5 · Double Cross (ambush, then the hospital)

**Set-up (phone call)**

| ID | Speaker | Line |
|---|---|---|
| C5-01 | DEX | *(phone, too friendly)* Boss wants you and Mia at the old car park. Big job. Come alone. |
| C5-02 | MIA | *(in the car)* Dex said "please". Dex never says "please". |
| C5-03 | JASON | Then we keep the engine running. |

**Ambush**

| ID | Speaker | Line |
|---|---|---|
| C5-04 | DEX | Nothing personal. Kane's cleaning house. |
| C5-05 | JASON | Mia, get down! |
| C5-06 | MIA | *(she's hit)* Jason... I'm hit. I'm okay. I'm not okay. |
| C5-07 | DEX | *(running off)* Finish them! |

**Getting her to the hospital (ambulance)**

| ID | Speaker | Line |
|---|---|---|
| C5-08 | JASON | Ambulance. Right there. Hold on, Mia. |
| C5-09 | MIA | You're stealing an ambulance... for me? That's sweet. |
| C5-10 | JASON | Stop talking. Save it. |
| C5-11 | MIA | *(weak, if you take a long time)* Jason... drive like a maniac. |
| C5-12 | MIA | *(if you crash)* Ow! I said maniac, not demolition! |
| C5-13 | JASON | *(arriving)* We're here. Stay with me. |

**At the hospital**

| ID | Speaker | Line |
|---|---|---|
| C5-14 | MIA | *(on the stretcher)* Kane tried to kill us. |
| C5-15 | JASON | Kane made a mistake. |
| C5-16 | MIA | Jason, don't. |
| C5-17 | JASON | He knows we've got nothing to lose now. That was his mistake. |

**Fail**

| ID | Speaker | Line |
|---|---|---|
| C5-18 | JASON | *(too slow, or Mia lost)* No... no, no. Again. |

---

## I5 · Room, before Chapter 6

| ID | Speaker | Line |
|---|---|---|
| I5-01 | MORENO | So you went after Victor Kane. A driver and a girl with a bullet in her. |
| I5-02 | JASON | Through-and-through. She was walking in two days. Complaining in one. |
| I5-03 | MORENO | And you went to the docks to kill him. |
| I5-04 | JASON | We went to the docks to burn him. Every car, every crate, every ledger. |
| I5-05 | MORENO | *(checks his watch)* It's four in the morning, Jason. |
| I5-06 | JASON | You said you had all night. |

## Chapter 6 · The Docks (burn the warehouse, face Kane)

**Start**

| ID | Speaker | Line |
|---|---|---|
| C6-01 | MIA | Six cars, one warehouse, one Kane. Easy. |
| C6-02 | JASON | You said that about the race. |
| C6-03 | MIA | And I was right about the race. |

**Burning the cars (one line for each car, played in order)**

| ID | Speaker | Line |
|---|---|---|
| C6-04 | MIA | That's one. |
| C6-05 | JASON | Three down. |
| C6-06 | MIA | Five! Last one's by the gate. |
| C6-07 | JASON | Six. |

**Dex**

| ID | Speaker | Line |
|---|---|---|
| C6-08 | DEX | Hotshot! You should've stayed a nobody! |
| C6-09 | JASON | *(after Dex goes down)* Should've stayed at the bar, Dex. |

**Kane (final cutscene in the burning warehouse)**

| ID | Speaker | Line |
|---|---|---|
| C6-10 | KANE | Look at this. Three years of work. You're a driver, Jason. You don't burn things. |
| C6-11 | JASON | You taught me a few new tricks. |
| C6-12 | KANE | Then learn this one. Everyone has a price. What's yours? |
| C6-13 | JASON | Wrong guy. |
| C6-14 | KANE | *(reaching for his gun)* Then it's... |
| | | *Two shots. Kane falls. Jason turns: Mia is holding the gun, shaking.* |
| C6-15 | MIA | ...He was going to shoot you. |
| C6-16 | JASON | *(takes the gun from her and wipes it on his shirt)* Give it to me. |
| C6-17 | MIA | Jason, what are you doing? |
| C6-18 | JASON | Boat's at the end of pier four. Go. |
| C6-19 | MIA | Not without you. |
| C6-20 | JASON | Sirens, Mia. Somebody has to keep them busy. Go! |
| | | *Mia runs. Jason stands in the fire light holding the gun. Red and blue lights fill the warehouse.* |

---

## F · Room, the ending

| ID | Speaker | Line |
|---|---|---|
| F01 | MORENO | Your prints. Your gun. Your story. |
| F02 | JASON | My story. |
| F03 | MORENO | Except you're a driver. You don't shoot people. You told me that yourself. |
| F04 | JASON | People change. |
| F05 | | *A knock. An officer leans in and whispers. Moreno's face drops.* |
| F06 | MORENO | A boat left pier four. Three hours ago. Coast guard lost it in the fog. |
| F07 | JASON | *(the first real smile)* Huh. Fog. |
| F08 | MORENO | You sat here all night... |
| F09 | JASON | You said you had all night, detective. So did she. |
| F10 | MORENO | *(long pause; he closes the folder)* Kane had half this building on his payroll. Those ledgers would have buried them all. |
| F11 | MORENO | You did me a favor and I can't even say thank you. |
| F12 | JASON | You can take the cuffs off. |
| F13 | MORENO | *(stands at the door)* ...Don't push it. |
| | | *The door closes. Jason looks at the photo of Mia on the table. The lamp buzzes. Black.* |
| | | *Caption: ALL NIGHT. Then: THE END... FOR NOW* |

---

## Lines that can be reused

Short lines for the whole game, so there's no silence in free roam.

| ID | Speaker | Line | When |
|---|---|---|---|
| G01 | MIA | *(phone)* You alive? Good. Kane's got work for you. | A new mission is ready |
| G02 | MIA | *(phone)* Missed you at the meet. Call me when you're done sightseeing. | Mission marker ignored for a while |
| G03 | JASON | Okay. One more time. | Retry after a fail |
| G04 | MORENO | *(room, only on a retry)* Let's try that part again. Slower. | Replaying a chapter from the menu |

## Notes for building it in the game

- **Room scenes:** each room scene (I1–I5, F) becomes one StoryScene asset, like `Story_00_Prologue`. They use the same room, cast and camera spots.
- **Mission cutscenes and phone calls:** these (C2–C6) need the missions to be built first. Only Chapter 1 exists today.
- **Speakers and placeholders:** the speaker names in capitals are exactly what shows on screen. Chapter 1's lines stay as Hamza wrote them, and line C1-13 is a suggestion for him.
- **Characters needed:** Kane, Dex and Rico need character models, and Moreno needs a detective model (he uses a uniformed cop model for now).
- **Recording:** about 170 lines in total, which is roughly 15–20 minutes of recording.
