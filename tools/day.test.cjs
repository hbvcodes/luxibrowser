const test=require('node:test');
const assert=require('node:assert/strict');
const {dateKey,group}=require('../Assets/Chrome/day.js');
test('local calendar moves across new year and leap day',()=>{
  assert.equal(dateKey(new Date(2026,11,31,23),1),'2027-01-01');
  assert.equal(dateKey(new Date(2024,1,28),1),'2024-02-29');
});
test('My day carries unfinished items over, ranks stars and counts only today’s completions',()=>{
  const items=[
    {title:'carry',due:'2026-12-20'},
    {title:'star',due:'2026-12-21',star:true},
    {title:'wait',due:'2026-12-22'},
    {done:'2026-12-21',finished:2},
    {done:'2026-12-20',finished:1}
  ].map(item=>({star:false,...item}));
  const {now,later,done,total,count}=group(items,'2026-12-21');
  assert.deepEqual(now.map(t=>t.title),['star','carry']);
  assert.deepEqual(later.map(t=>t.title),['wait']);
  assert.deepEqual([done.length,total,count],[2,3,1]);
  assert.equal(group(items,'2026-12-22').total,3);
});
