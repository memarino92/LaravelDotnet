<?php
require $argv[3];
$spec=json_decode(file_get_contents(__DIR__.'/reference-framework/suites.json'),true,flags:JSON_THROW_ON_ERROR)['console-sections'];
if(hash_file('sha256',$argv[1].'/ConsoleSectionOutputTest.php')!==$spec['files']['Tests/Output/ConsoleSectionOutputTest.php']) throw new RuntimeException('Original section tests changed.');
foreach($spec['runtimeFiles'] as $file=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$file)!==$hash) throw new RuntimeException('Pinned section runtime changed: '.$file);
$file=fopen($argv[2],'wb'); fwrite($file,"{\n\"reference\":\"Pinned ConsoleSectionOutput real stream writes, replacement, width, viewport and sibling redraws.\",\n\"cases\":[\n"); $first=true;
try {
    foreach([false,true] as $decorated) foreach([8,16,32,64,128,256] as $verbosity) foreach([1,5,10,80] as $columns) foreach([0,1,2,-1] as $height) foreach(['hello','日本語','a😀b',"a\tb",'<info>green</info>','\\<info\\>literal',"first\r\nsecond","\e[32mtext\e[39m"] as $message) {
        putenv('COLUMNS='.$columns); $stream=fopen('php://memory','w+'); $sections=[]; $formatter=new Symfony\Component\Console\Formatter\OutputFormatter($decorated);
        $a=new Symfony\Component\Console\Output\ConsoleSectionOutput($stream,$sections,$verbosity,$decorated,$formatter);
        $b=new Symfony\Component\Console\Output\ConsoleSectionOutput($stream,$sections,$verbosity,$decorated,$formatter);
        $frames=[];
        foreach([['a-write','start'],['b-line',$message],['a-write',$message],['b-overwrite'],['a-clear',1],['a-line','<info>done</info>'],['a-height',1],['a-lines'],['b-clear',null],['a-height',$height],['a-clear',100],['b-add',$message],['b-submit'],['b-last']] as $action) {
            $added=null;
            match($action[0]) {
                'a-write'=>$a->write($action[1]), 'b-line'=>$b->writeln($action[1]), 'b-overwrite'=>$b->overwrite(['<info>replacement</info>','日本']),
                'a-clear'=>$a->clear($action[1]), 'a-line'=>$a->writeln($action[1]), 'a-height'=>$a->setMaxHeight($action[1]), 'a-lines'=>$a->writeln(['一','二','三']),
                'b-clear'=>$b->clear($action[1]), 'b-add'=>$added=$b->addContent($action[1],false), 'b-submit'=>$b->addNewLineOfInputSubmit(), 'b-last'=>$b->overwrite('last'),
            };
            rewind($stream); $output=stream_get_contents($stream); ftruncate($stream,0); rewind($stream);
            $frames[]=['action'=>$action,'output'=>$output,'content'=>[$a->getContent(),$b->getContent()],'visible'=>[$a->getVisibleContent(),$b->getVisibleContent()],'added'=>$added];
        }
        fclose($stream); $row=compact('decorated','verbosity','columns','height','message','frames')+['newline'=>PHP_EOL];
        fwrite($file,($first?'':",\n").json_encode($row,JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)); $first=false;
    }
    fwrite($file,"\n]}\n");
} finally { fclose($file); }
