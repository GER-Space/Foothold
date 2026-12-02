#!/usr/bin/bash
#
PROJECTNAME=Foothold

cd "$(dirname "$0")"

VERSION=`grep -i AssemblyFileVersion src/Properties/AssemblyInfo.cs | cut -d "\"" -f 2`

MAJOR=`echo ${VERSION} | cut -d "." -f 1`
MINOR=`echo ${VERSION} | cut -d "." -f 2`
PATCH=`echo ${VERSION} | cut -d "." -f 3`
BUILD=`echo ${VERSION} | cut -d "." -f 4`

if test -n "$1" ; then
	VERSION=${VERSION}_$1
fi

FILENAME="${PROJECTNAME}-${VERSION}.zip"
rm -f "$FILENAME"

sed -i "/\"VERSION\":/,/}/ s/MAJOR\":[0-9]*/MAJOR\":$MAJOR/" GameData/${PROJECTNAME}/${PROJECTNAME}.version
sed -i "/\"VERSION\":/,/}/ s/MINOR\":[0-9]*/MINOR\":$MINOR/" GameData/${PROJECTNAME}/${PROJECTNAME}.version
sed -i "/\"VERSION\":/,/}/ s/PATCH\":[0-9]*/PATCH\":$PATCH/" GameData/${PROJECTNAME}/${PROJECTNAME}.version
sed -i "/\"VERSION\":/,/}/ s/BUILD\":.*/BUILD\":$BUILD/" GameData/${PROJECTNAME}/${PROJECTNAME}.version

# the settings file is created per install and must not be shipped
/c/Program\ Files/7-Zip/7z.exe a -r "$FILENAME" GameData -xr!PluginData -xr!*.pdb
