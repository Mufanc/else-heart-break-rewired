#!/usr/bin/env python3
"""Validate dialogue catalogs without changing game source or identifiers."""
import argparse
import collections
import json
from pathlib import Path
import re
import sys

PAIR = re.compile(r'^"(.*)"\s*=>\s*"(.*)"\s*$')
SOURCE_PAIR = re.compile(r'^"(.*)"\s*=>\s*(.*)$')
TOKENS = re.compile(r'\{\d+(?:[^{}]*)\}|\$\d+(?:\.\d+)?|\[[A-Z_][A-Z_0-9]*\]|\b[A-Za-z][A-Za-z0-9]*_[A-Za-z0-9_]+\b')
# Here Will is a modal verb, rather than the character's name.
NAME_EXCEPTIONS = {
    ('Police_Prisoned', 'Well, yes I am the Chief of Police, sure'): {'Police'},
    ('Petra_AfterStalking', 'Will do'): {'Will'},
    ('Petra_CakeParty', "I guess we'll find out tomorrow. Will you be at the ministry?"): {'Will'},
    ('Pixie_HackerTrial1', 'Will you go get and come back here?'): {'Will'},
    ('Glenn_Arrival', 'Will do'): {'Will'},
    ('Dorian_CakeParty', 'Will they put him through a test or?'): {'Will'},
    ('Monad_HackerTrial1', 'Will do'): {'Will'},
    ('Fib_AfterStalking', 'Will that affect the rest of the program then?'): {'Will'},
}
UNCHANGED_CODE = {
    ('Hank_FirstLecture.eng.mtf', 'SetColor(1, 1, 1)'),
    ('Hank_FirstLecture.eng.mtf', 'var red = 0.7'),
    ('Hank_FirstLecture.eng.mtf', 'var blue = Random()'),
    ('Roby_VoluntaryTeachers.eng.mtf', "var name = 'Roby'"),
}
CALL = re.compile(r'\b[A-Z][A-Za-z0-9_]*\([^\n)]*\)')

def rows(path, strict):
    result = {}
    errors = []
    for number, line in enumerate(path.read_text(encoding='utf-8-sig').splitlines(), 1):
        if not line.strip() or line.lstrip().startswith('#'):
            continue
        match = PAIR.fullmatch(line)
        if not match:
            if strict:
                errors.append(f'{path.name}:{number}: invalid mapping')
                continue
            source = SOURCE_PAIR.fullmatch(line)
            if not source:
                continue
            key, value = source.groups()
            value = value.strip('"')
        else:
            key, value = match.groups()
        if key in result and result[key] != value:
            errors.append(f'{path.name}:{number}: conflicting duplicate key')
        result[key] = value
        if strict and not value:
            errors.append(f'{path.name}:{number}: empty translation')
    return result, errors

def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('project', type=Path)
    parser.add_argument('--require-complete', action='store_true')
    args = parser.parse_args()
    original = args.project/'InitData/Translations/English'
    translated = args.project/'InitData/Translations/ChineseSimplified'
    errors = []
    completed = 0
    missing = []
    names = {p.name for p in (args.project/'InitData/Grimm/Characters').iterdir() if p.is_dir()}
    names.update(('Dorisburg','Devotchka','Wellspring','Sebbe','Sebastian','Longson','Monad','Ministry','Outpost','Miman'))
    for source in sorted(original.glob('*.eng.mtf')):
        if source.name.startswith(('Setup','Test')):
            continue
        target = translated/source.name.replace('.eng.mtf','.zh-Hans.mtf')
        if not target.exists():
            missing.append(source.name)
            continue
        src, _ = rows(source, False)
        dst, issues = rows(target, True)
        errors.extend(issues)
        if set(src) != set(dst):
            errors.append(f'{target.name}: keys differ ({len(set(src)-set(dst))} missing, {len(set(dst)-set(src))} unknown)')
        for key, value in dst.items():
            if key not in src:
                continue
            english = src[key]
            for token in TOKENS.findall(english):
                if token not in value:
                    errors.append(f'{target.name}: protected token changed: {token}')
            for code in CALL.findall(key) or CALL.findall(english):
                if code not in value:
                    errors.append(f'{target.name}: code fragment changed: {code}')
            ignored_names = NAME_EXCEPTIONS.get((source.name.removesuffix('.eng.mtf'), english), set())
            for name in names - ignored_names:
                if re.search(r'(?<![A-Za-z0-9_])'+re.escape(name)+r'(?![A-Za-z0-9_])',english) and name not in value:
                    errors.append(f'{target.name}: protected name missing: {name}')
            if english and re.search('[A-Za-z]',english) and value == english and len(english.split()) > 2 and (source.name, english) not in UNCHANGED_CODE:
                errors.append(f'{target.name}: unchanged English text: {english[:70]}')
        completed += 1
    if args.require_complete and missing:
        errors.append(f'{len(missing)} untranslated files remain')
    print(json.dumps({'completed_files':completed,'missing_files':len(missing),'errors':errors,'missing':missing},ensure_ascii=False,indent=2))
    return int(bool(errors))

if __name__ == '__main__':
    sys.exit(main())
