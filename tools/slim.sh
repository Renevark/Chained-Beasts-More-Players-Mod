#!/bin/sh
# slim.sh <file.c> <fromLine> <toLine>: print a decompile range without declarations and il2cpp boilerplate
sed -n "$2,$3p" "$1" | grep -vE '^\s*(undefined[0-9]*|u?longlong|u?int|char|code|byte|float|double|bool|u?short)\s+\**[a-zA-Z_0-9]+;$|puStack_[0-9a-f]+ = |^\s*$|FUN_18053e6a0|DAT_[0-9a-f]+ = .\\x01.;|pcVar[0-9]+ = \(code \*\)swi|func_0x00018053e9e0|WARNING: Globals'
